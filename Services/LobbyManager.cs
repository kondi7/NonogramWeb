using System.Collections.Concurrent;
using System.Linq;
using NonogramWeb.Models;

namespace NonogramWeb.Services;

public class LobbyManager
{
    private readonly ConcurrentDictionary<string, Lobby> _lobbies = new();
    private readonly PuzzlePool _puzzlePool;

    public LobbyManager(PuzzlePool puzzlePool)
    {
        _puzzlePool = puzzlePool;
    }

    public async Task<(Lobby? lobby, string? error)> CreateLobbyAsync(string name, string? password, PuzzleChoice puzzle)
    {
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (null, "Lobby name is required.");
        if (name.Length > 40) return (null, "Lobby name is too long (40 characters max).");

        var (board, error) = await BuildBoardAsync(puzzle);
        if (board is null) return (null, error ?? "Could not set up that puzzle.");

        string id = Guid.NewGuid().ToString("N")[..8];
        var lobby = new Lobby(id, name, password, board);
        _lobbies[id] = lobby;
        return (lobby, null);
    }

    public bool TryGetLobby(string id, out Lobby? lobby) => _lobbies.TryGetValue(id, out lobby);

    public int RemoveEmptyLobbies(TimeSpan grace)
    {
        int removed = 0;
        foreach (var kvp in _lobbies)
        {
            if (kvp.Value.IsEmptyFor(grace) && _lobbies.TryRemove(kvp.Key, out _))
            {
                removed++;
            }
        }
        return removed;
    }

    public IEnumerable<object> ListLobbies() =>
        _lobbies.Values.OrderByDescending(l => l.CreatedAt).Select(l => l.GetSummary());

    public async Task<(Board? board, string? error)> BuildBoardAsync(PuzzleChoice choice)
    {
        if (choice.Source == "pool")
        {
            var stored = _puzzlePool.Get(choice.PuzzleId ?? "");
            if (stored is null) return (null, "Unknown pregenerated puzzle.");
            return (new Board(stored.Rows, stored.Cols, (int[])stored.Solution.Clone()), null);
        }

        int rows = choice.Rows ?? 0;
        int cols = choice.Cols ?? 0;
        if (rows < PuzzleGenerator.MinSize || rows > PuzzleGenerator.MaxSize ||
            cols < PuzzleGenerator.MinSize || cols > PuzzleGenerator.MaxSize)
        {
            return (null, $"Random puzzles must be between {PuzzleGenerator.MinSize} and {PuzzleGenerator.MaxSize} on each side.");
        }

        int[]? solution = await Task.Run(() => PuzzleGenerator.GenerateUniquePuzzle(rows, cols));
        if (solution is null) return (null, "Could not generate a uniquely-solvable puzzle at that size - try again or pick a different size.");

        return (new Board(rows, cols, solution), null);
    }
}
