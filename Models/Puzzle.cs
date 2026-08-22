namespace NonogramWeb.Models;

public class StoredPuzzle
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Rows { get; set; }
    public int Cols { get; set; }
    public int[] Solution { get; set; } = Array.Empty<int>();
}
