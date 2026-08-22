using System.Text.Json;
using NonogramWeb.Models;

namespace NonogramWeb.Services;

public class PuzzlePool
{
    private readonly List<StoredPuzzle> _puzzles;

    public PuzzlePool()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Data", "puzzles.json");
        string json = File.ReadAllText(path);
        _puzzles = JsonSerializer.Deserialize<List<StoredPuzzle>>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? new List<StoredPuzzle>();
    }

    public IEnumerable<object> ListSummaries() =>
        _puzzles.Select(p => new { id = p.Id, name = p.Name, rows = p.Rows, cols = p.Cols });

    public StoredPuzzle? Get(string id) =>
        _puzzles.FirstOrDefault(p => p.Id == id);
}
