namespace NonogramWeb.Models;

public record PuzzleChoice(string Source, string? PuzzleId, int? Rows, int? Cols);
