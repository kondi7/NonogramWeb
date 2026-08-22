namespace NonogramWeb.Models;

public class Board
{
    public int Rows { get; }
    public int Cols { get; }
    public int[] Solution { get; }
    public int[] CellStates { get; private set; }
    public bool Solved { get; private set; }

    public Board(int rows, int cols, int[] solution)
    {
        Rows = rows;
        Cols = cols;
        Solution = solution;
        CellStates = new int[rows * cols];
        Solved = false;
    }

    public void CycleCell(int index)
    {
        if (Solved) return;
        if (index < 0 || index >= CellStates.Length) return;

        CellStates[index] = (CellStates[index] + 1) % 4;
        CheckWin();
    }

    public void SetCell(int index, int state)
    {
        if (Solved) return;
        if (index < 0 || index >= CellStates.Length) return;
        if (state < 0 || state > 3) return;

        CellStates[index] = state;
        CheckWin();
    }

    public void Reset()
    {
        Solved = false;
        for (int i = 0; i < CellStates.Length; i++)
        {
            CellStates[i] = 0;
        }
    }

    private void CheckWin()
    {
        for (int i = 0; i < Solution.Length; i++)
        {
            bool shouldBeFilled = Solution[i] == 1;
            bool isFilled = CellStates[i] == 1;
            if (shouldBeFilled != isFilled) return;
        }
        Solved = true;
    }

    public string GetRowClue(int row)
    {
        var clue = "";
        int run = 0;
        for (int col = 0; col < Cols; col++)
        {
            int index = row * Cols + col;
            if (Solution[index] == 1) run++;
            else if (run > 0) { clue += run + " "; run = 0; }
        }
        if (run > 0) clue += run + " ";
        return string.IsNullOrWhiteSpace(clue) ? "0" : clue.Trim();
    }

    public string GetColumnClue(int col)
    {
        var numbers = new List<int>();
        int run = 0;
        for (int row = 0; row < Rows; row++)
        {
            int index = row * Cols + col;
            if (Solution[index] == 1) run++;
            else if (run > 0) { numbers.Add(run); run = 0; }
        }
        if (run > 0) numbers.Add(run);

        return numbers.Count == 0 ? "0" : string.Join("\n", numbers);
    }
}
