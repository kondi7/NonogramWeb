using System.Collections.Concurrent;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using NonogramWeb.Models;

namespace NonogramWeb.Services;

public class Lobby
{
    public string Id { get; }
    public string Name { get; }
    public DateTime CreatedAt { get; } = DateTime.UtcNow;

    private readonly string? _passwordHash;
    private readonly string? _passwordSalt;
    public bool HasPassword => _passwordHash is not null;

    private readonly object _boardLock = new();
    private Board _board;

    private readonly object _playersLock = new();
    private readonly ConcurrentDictionary<string, string> _players = new();
    private readonly ConcurrentDictionary<string, Connection> _sockets = new();
    private readonly ConcurrentDictionary<string, int> _clickCounts = new();

    private readonly HashSet<string> _kickedUsernames = new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, DateTime> _connectedAt = new();

    private readonly object _presenceLock = new();
    private DateTime? _emptySince = DateTime.UtcNow;

    public Lobby(string id, string name, string? password, Board initialBoard)
    {
        Id = id;
        Name = name;
        _board = initialBoard;

        if (!string.IsNullOrEmpty(password))
        {
            _passwordSalt = Guid.NewGuid().ToString("N");
            _passwordHash = PasswordHasher.Hash(password, _passwordSalt);
        }
    }

    public bool CheckPassword(string? password)
    {
        if (_passwordHash is null) return true;
        if (string.IsNullOrEmpty(password)) return false;
        return PasswordHasher.Hash(password, _passwordSalt!) == _passwordHash;
    }

    public int PlayerCount => _sockets.Count;

    public bool IsEmptyFor(TimeSpan grace)
    {
        lock (_presenceLock)
        {
            return _emptySince is not null && DateTime.UtcNow - _emptySince.Value > grace;
        }
    }

    public object GetSummary()
    {
        lock (_boardLock)
        {
            return new
            {
                id = Id,
                name = Name,
                locked = HasPassword,
                rows = _board.Rows,
                cols = _board.Cols,
                players = PlayerCount
            };
        }
    }

    public async Task SetPuzzleAsync(Board newBoard)
    {
        object payload;
        lock (_boardLock)
        {
            _board = newBoard;

            var rowClues = new List<string>();
            var colClues = new List<string>();
            for (int r = 0; r < _board.Rows; r++) rowClues.Add(_board.GetRowClue(r));
            for (int c = 0; c < _board.Cols; c++) colClues.Add(_board.GetColumnClue(c));

            payload = new
            {
                type = "puzzle",
                rows = _board.Rows,
                cols = _board.Cols,
                rowClues,
                colClues,
                cellStates = (int[])_board.CellStates.Clone(),
                solved = _board.Solved
            };
        }

        await BroadcastAsync(JsonSerializer.Serialize(payload));
    }

    public bool TryAddPlayer(string username, out string playerId, out string? error)
    {
        lock (_playersLock)
        {
            if (_kickedUsernames.Contains(username))
            {
                playerId = "";
                error = "You were removed from this lobby by the host and can't rejoin.";
                return false;
            }

            bool taken = _players.Values.Any(existing => string.Equals(existing, username, StringComparison.OrdinalIgnoreCase));
            if (taken)
            {
                playerId = "";
                error = "That username is already taken in this lobby.";
                return false;
            }

            playerId = Guid.NewGuid().ToString("N");
            _players[playerId] = username;
            error = null;
            return true;
        }
    }

    public bool IsValidPlayer(string playerId) => _players.ContainsKey(playerId);

    public object GetPuzzleInfo()
    {
        var rowClues = new List<string>();
        var colClues = new List<string>();

        lock (_boardLock)
        {
            for (int r = 0; r < _board.Rows; r++) rowClues.Add(_board.GetRowClue(r));
            for (int c = 0; c < _board.Cols; c++) colClues.Add(_board.GetColumnClue(c));

            return new
            {
                rows = _board.Rows,
                cols = _board.Cols,
                rowClues,
                colClues
            };
        }
    }

    public async Task HandleSocketAsync(string playerId, WebSocket socket)
    {
        if (!IsValidPlayer(playerId))
        {
            await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Unknown player", CancellationToken.None);
            return;
        }

        var connection = new Connection(socket);

        object initialState;
        lock (_boardLock)
        {
            initialState = new
            {
                type = "state",
                cellStates = (int[])_board.CellStates.Clone(),
                solved = _board.Solved
            };
            _sockets[playerId] = connection;
        }

        _connectedAt[playerId] = DateTime.UtcNow;
        lock (_presenceLock) { _emptySince = null; }

        await SendOrRemoveAsync(playerId, connection, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(initialState)));

        await BroadcastAsync(JsonSerializer.Serialize(BuildPlayersPayload()));

        var buffer = new byte[4096];

        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                    break;
                }

                string json = Encoding.UTF8.GetString(buffer, 0, result.Count);
                await HandleMessageAsync(playerId, json);
            }
        }
        catch (WebSocketException)
        {
        }
        finally
        {
            _sockets.TryRemove(playerId, out _);
            _connectedAt.TryRemove(playerId, out _);
            _players.TryRemove(playerId, out _);

            if (_sockets.IsEmpty)
            {
                lock (_presenceLock) { _emptySince = DateTime.UtcNow; }
            }

            await BroadcastAsync(JsonSerializer.Serialize(BuildPlayersPayload()));
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private async Task HandleMessageAsync(string playerId, string json)
    {
        IncomingMessage? msg;
        try
        {
            msg = JsonSerializer.Deserialize<IncomingMessage>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return;
        }

        if (msg is null) return;

        if (msg.Type == "click")
        {
            int index = msg.Index;
            int newState;
            bool solved;

            lock (_boardLock)
            {
                if (index < 0 || index >= _board.CellStates.Length)
                {
                    return;
                }

                if (msg.Action == "paint")
                {
                    _board.SetCell(index, msg.State);
                }
                else
                {
                    _board.CycleCell(index);
                }

                newState = _board.CellStates[index];
                solved = _board.Solved;
            }

            int clicks = _clickCounts.AddOrUpdate(playerId, 1, (_, count) => count + 1);
            string username = _players.TryGetValue(playerId, out var name) ? name : "unknown";

            var payload = JsonSerializer.Serialize(new
            {
                type = "cellUpdate",
                index,
                state = newState,
                solved,
                username,
                clicks
            });
            await BroadcastAsync(payload);
        }
        else if (msg.Type == "reset")
        {
            lock (_boardLock)
            {
                _board.Reset();
            }
            await BroadcastAsync(JsonSerializer.Serialize(BuildStatePayload()));
        }
        else if (msg.Type == "kick")
        {
            if (!string.IsNullOrEmpty(msg.TargetId))
            {
                await KickPlayerAsync(playerId, msg.TargetId);
            }
        }
    }

    private object BuildStatePayload()
    {
        lock (_boardLock)
        {
            return new
            {
                type = "state",
                cellStates = (int[])_board.CellStates.Clone(),
                solved = _board.Solved
            };
        }
    }

    private object BuildPlayersPayload()
    {
        string? hostId = GetHostId();
        var list = _sockets.Keys.Select(id => new
        {
            id,
            username = _players.TryGetValue(id, out var name) ? name : "unknown",
            clicks = _clickCounts.GetValueOrDefault(id, 0),
            isHost = id == hostId
        }).ToList();

        return new { type = "players", players = list };
    }

    private string? GetHostId()
    {
        return _sockets.Keys
            .OrderBy(id => _connectedAt.TryGetValue(id, out var t) ? t : DateTime.MaxValue)
            .FirstOrDefault();
    }

    public bool IsHost(string playerId) => GetHostId() == playerId;

    private async Task KickPlayerAsync(string requesterId, string targetPlayerId)
    {
        if (targetPlayerId == requesterId) return;

        string? hostId = GetHostId();
        if (hostId != requesterId) return;

        if (!_sockets.TryRemove(targetPlayerId, out var connection)) return;

        if (_players.TryRemove(targetPlayerId, out var kickedUsername))
        {
            lock (_playersLock)
            {
                _kickedUsernames.Add(kickedUsername);
            }
        }
        _connectedAt.TryRemove(targetPlayerId, out _);
        _clickCounts.TryRemove(targetPlayerId, out _);

        if (_sockets.IsEmpty)
        {
            lock (_presenceLock) { _emptySince = DateTime.UtcNow; }
        }

        try
        {
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { type = "kicked" }));
            await connection.SendLock.WaitAsync();
            try
            {
                if (connection.Socket.State == WebSocketState.Open)
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await connection.Socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cts.Token);
                    await connection.Socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "Kicked by host", CancellationToken.None);
                }
            }
            finally
            {
                connection.SendLock.Release();
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
        }

        await BroadcastAsync(JsonSerializer.Serialize(BuildPlayersPayload()));
    }

    private async Task BroadcastAsync(string payload)
    {
        var bytes = Encoding.UTF8.GetBytes(payload);

        var sends = _sockets.ToArray()
            .Select(kvp => SendOrRemoveAsync(kvp.Key, kvp.Value, bytes));

        await Task.WhenAll(sends);
    }

    private async Task SendOrRemoveAsync(string playerId, Connection connection, byte[] bytes)
    {
        var socket = connection.Socket;
        if (socket.State != WebSocketState.Open) return;

        await connection.SendLock.WaitAsync();
        try
        {
            if (socket.State != WebSocketState.Open) return;

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cts.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            _sockets.TryRemove(playerId, out _);
        }
        finally
        {
            connection.SendLock.Release();
        }
    }

    private sealed class Connection
    {
        public WebSocket Socket { get; }
        public SemaphoreSlim SendLock { get; } = new(1, 1);

        public Connection(WebSocket socket)
        {
            Socket = socket;
        }
    }

    private class IncomingMessage
    {
        public string Type { get; set; } = "";
        public int Index { get; set; }

        public string Action { get; set; } = "cycle";
        public int State { get; set; }

        public string? TargetId { get; set; }
    }
}
