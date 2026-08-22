using NonogramWeb.Models;
using NonogramWeb.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<PuzzlePool>();
builder.Services.AddSingleton<LobbyManager>();
builder.Services.AddHostedService<LobbyReaper>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseWebSockets();

app.MapGet("/api/puzzles", (PuzzlePool pool) =>
{
    return Results.Ok(pool.ListSummaries());
});

app.MapGet("/api/lobbies", (LobbyManager lobbies) =>
{
    return Results.Ok(lobbies.ListLobbies());
});

app.MapPost("/api/lobbies", async (CreateLobbyRequest req, LobbyManager lobbies) =>
{
    var choice = new PuzzleChoice(req.Source, req.PuzzleId, req.Rows, req.Cols);
    var (lobby, error) = await lobbies.CreateLobbyAsync(req.Name, req.Password, choice);

    if (lobby is null)
    {
        return Results.BadRequest(new { error });
    }

    return Results.Ok(new { lobbyId = lobby.Id, name = lobby.Name, locked = lobby.HasPassword });
});

app.MapPost("/api/lobbies/{lobbyId}/join", (string lobbyId, JoinLobbyRequest req, LobbyManager lobbies) =>
{
    if (!lobbies.TryGetLobby(lobbyId, out var lobby) || lobby is null)
    {
        return Results.NotFound(new { error = "Lobby not found." });
    }

    if (string.IsNullOrWhiteSpace(req.Username))
    {
        return Results.BadRequest(new { error = "Username required" });
    }

    if (!lobby.CheckPassword(req.Password))
    {
        return Results.Json(new { error = "Wrong password." }, statusCode: StatusCodes.Status401Unauthorized);
    }

    if (!lobby.TryAddPlayer(req.Username.Trim(), out string playerId, out string? joinError))
    {
        return Results.Json(new { error = joinError }, statusCode: StatusCodes.Status409Conflict);
    }

    return Results.Ok(new { playerId, username = req.Username.Trim(), lobbyId = lobby.Id, lobbyName = lobby.Name });
});

app.MapGet("/api/lobbies/{lobbyId}/puzzle", (string lobbyId, LobbyManager lobbies) =>
{
    if (!lobbies.TryGetLobby(lobbyId, out var lobby) || lobby is null)
    {
        return Results.NotFound(new { error = "Lobby not found." });
    }

    return Results.Ok(lobby.GetPuzzleInfo());
});

app.MapPost("/api/lobbies/{lobbyId}/newpuzzle", async (string lobbyId, NewPuzzleRequest req, LobbyManager lobbies) =>
{
    if (!lobbies.TryGetLobby(lobbyId, out var lobby) || lobby is null)
    {
        return Results.NotFound(new { error = "Lobby not found." });
    }

    if (string.IsNullOrEmpty(req.PlayerId) || !lobby.IsValidPlayer(req.PlayerId))
    {
        return Results.Json(new { error = "Unknown player." }, statusCode: StatusCodes.Status401Unauthorized);
    }

    if (!lobby.IsHost(req.PlayerId))
    {
        return Results.Json(new { error = "Only the host can start a new puzzle." }, statusCode: StatusCodes.Status403Forbidden);
    }

    var choice = new PuzzleChoice(req.Source, req.PuzzleId, req.Rows, req.Cols);
    var (board, error) = await lobbies.BuildBoardAsync(choice);
    if (board is null)
    {
        return Results.BadRequest(new { error });
    }

    await lobby.SetPuzzleAsync(board);
    return Results.Ok(new { rows = board.Rows, cols = board.Cols });
});

app.Map("/ws", async (HttpContext context, LobbyManager lobbies) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    string? lobbyId = context.Request.Query["lobbyId"];
    string? playerId = context.Request.Query["playerId"];

    if (string.IsNullOrEmpty(lobbyId) || !lobbies.TryGetLobby(lobbyId, out var lobby) || lobby is null)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    if (string.IsNullOrEmpty(playerId) || !lobby.IsValidPlayer(playerId))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    var socket = await context.WebSockets.AcceptWebSocketAsync();
    await lobby.HandleSocketAsync(playerId, socket);
});

app.Run();

record CreateLobbyRequest(string Name, string? Password, string Source, string? PuzzleId, int? Rows, int? Cols);
record JoinLobbyRequest(string Username, string? Password);
record NewPuzzleRequest(string Source, string? PuzzleId, int? Rows, int? Cols, string PlayerId);
