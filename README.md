# NonogramWeb

A multiplayer web application for solving nonograms together in shared lobbies, built with ASP.NET Core.

## Features

- Create and join lobbies, with optional password protection
- Real-time collaborative solving — every move is synced to all players instantly
- Choose from 10 pregenerated puzzles or generate a random one (3–20 cells per side)
- Random puzzles are guaranteed to have a unique, logically solvable solution
- Multiple brushes: fill, flag, assume, erase and cycle
- Host controls: start a new puzzle and remove players from the lobby
- Player list with per-player click counts
- Lobby search by name
- Automatic cleanup of empty lobbies

## Requirements

- [.NET SDK](https://dotnet.microsoft.com/download) (v8 or higher)

## How to run

1. Clone the repository:

```
git clone https://github.com/kondi7/NonogramWeb.git
```

2. Navigate to the project folder:

```
cd NonogramWeb
```

3. Run the application:

```
dotnet run
```

4. Open in browser: `http://localhost:5000`

## Technologies

- ASP.NET Core (Minimal APIs) — web framework / REST API
- WebSockets — real-time board synchronization
- JSON — pregenerated puzzle storage
- HTML / CSS — UI and styling
- JavaScript — client logic, board rendering, lobby browser
