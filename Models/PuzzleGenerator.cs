using System.Linq;

namespace NonogramWeb.Models;

public static class PuzzleGenerator
{
    private static readonly Random Rng = new();

    public const int MinSize = 3;
    public const int MaxSize = 20;

    public static int[]? GenerateUniquePuzzle(int rows, int cols, double fillRatio = 0.45, int maxAttempts = 300)
    {
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            int[] candidate = RandomGrid(rows, cols, fillRatio);
            if (IsUniquelySolvable(candidate, rows, cols))
            {
                return candidate;
            }
        }
        return null;
    }

    private static int[] RandomGrid(int rows, int cols, double fillRatio)
    {
        int[] grid = new int[rows * cols];
        for (int i = 0; i < grid.Length; i++)
        {
            grid[i] = Rng.NextDouble() < fillRatio ? 1 : 0;
        }
        return grid;
    }

    public static bool IsUniquelySolvable(int[] solution, int rows, int cols)
    {
        List<int[]> rowRuns = new();
        List<int[]> colRuns = new();

        for (int r = 0; r < rows; r++) rowRuns.Add(GetRuns(GetRow(solution, cols, r), cols));
        for (int c = 0; c < cols; c++) colRuns.Add(GetRuns(GetCol(solution, rows, cols, c), rows));

        int[] known = new int[rows * cols];
        for (int i = 0; i < known.Length; i++) known[i] = -1;

        bool changed = true;
        int iterations = 0;

        while (changed && iterations < 100)
        {
            changed = false;
            iterations++;

            for (int r = 0; r < rows; r++)
            {
                int[] lineKnown = GetRowKnown(known, cols, r);
                int[]? result = SolveLine(lineKnown, rowRuns[r]);
                if (result == null) return false;
                if (ApplyRowKnown(known, cols, r, result)) changed = true;
            }

            for (int c = 0; c < cols; c++)
            {
                int[] lineKnown = GetColKnown(known, rows, cols, c);
                int[]? result = SolveLine(lineKnown, colRuns[c]);
                if (result == null) return false;
                if (ApplyColKnown(known, rows, cols, c, result)) changed = true;
            }
        }

        for (int i = 0; i < known.Length; i++)
        {
            if (known[i] == -1) return false;
        }
        return true;
    }

    private static int[] GetRuns(int[] line, int _)
    {
        var runs = new List<int>();
        int run = 0;
        foreach (int v in line)
        {
            if (v == 1) run++;
            else if (run > 0) { runs.Add(run); run = 0; }
        }
        if (run > 0) runs.Add(run);
        if (runs.Count == 0) runs.Add(0);
        return runs.ToArray();
    }

    private static int[] GetRow(int[] solution, int cols, int r)
    {
        int[] row = new int[cols];
        for (int c = 0; c < cols; c++) row[c] = solution[r * cols + c];
        return row;
    }

    private static int[] GetCol(int[] solution, int rows, int cols, int c)
    {
        int[] col = new int[rows];
        for (int r = 0; r < rows; r++) col[r] = solution[r * cols + c];
        return col;
    }

    private static int[] GetRowKnown(int[] known, int cols, int r)
    {
        int[] line = new int[cols];
        for (int c = 0; c < cols; c++) line[c] = known[r * cols + c];
        return line;
    }

    private static int[] GetColKnown(int[] known, int rows, int cols, int c)
    {
        int[] line = new int[rows];
        for (int r = 0; r < rows; r++) line[r] = known[r * cols + c];
        return line;
    }

    private static bool ApplyRowKnown(int[] known, int cols, int r, int[] result)
    {
        bool changed = false;
        for (int c = 0; c < cols; c++)
        {
            int idx = r * cols + c;
            if (known[idx] == -1 && result[c] != -1) { known[idx] = result[c]; changed = true; }
        }
        return changed;
    }

    private static bool ApplyColKnown(int[] known, int rows, int cols, int c, int[] result)
    {
        bool changed = false;
        for (int r = 0; r < rows; r++)
        {
            int idx = r * cols + c;
            if (known[idx] == -1 && result[r] != -1) { known[idx] = result[r]; changed = true; }
        }
        return changed;
    }

    private static int[]? SolveLine(int[] lineKnown, int[] runs)
    {
        int length = lineKnown.Length;
        var validPlacements = new List<int[]>();
        int[] current = new int[length];
        GeneratePlacements(current, 0, 0, runs, lineKnown, validPlacements);

        if (validPlacements.Count == 0) return null;

        int[] agreed = new int[length];
        for (int i = 0; i < length; i++)
        {
            int firstVal = validPlacements[0][i];
            bool allSame = validPlacements.All(p => p[i] == firstVal);
            agreed[i] = allSame ? firstVal : -1;
        }
        return agreed;
    }

    private static void GeneratePlacements(int[] current, int pos, int runIndex, int[] runs, int[] lineKnown, List<int[]> results)
    {
        int length = current.Length;

        if (runIndex >= runs.Length || runs[runIndex] == 0)
        {
            int[] finished = (int[])current.Clone();
            for (int i = pos; i < length; i++) finished[i] = 0;
            if (MatchesKnown(finished, lineKnown)) results.Add(finished);
            return;
        }

        int runLen = runs[runIndex];
        int remainingRunsLength = 0;
        for (int i = runIndex; i < runs.Length; i++) remainingRunsLength += runs[i];
        remainingRunsLength += runs.Length - runIndex - 1;

        for (int start = pos; start + runLen <= length - (remainingRunsLength - runLen); start++)
        {
            int[] attempt = (int[])current.Clone();
            for (int i = pos; i < start; i++) attempt[i] = 0;
            for (int i = start; i < start + runLen; i++) attempt[i] = 1;

            int nextPos = start + runLen + 1;

            if (runIndex == runs.Length - 1)
            {
                int[] finished = (int[])attempt.Clone();
                for (int i = start + runLen; i < length; i++) finished[i] = 0;
                if (MatchesKnown(finished, lineKnown)) results.Add(finished);
            }
            else
            {
                GeneratePlacements(attempt, nextPos, runIndex + 1, runs, lineKnown, results);
            }
        }
    }

    private static bool MatchesKnown(int[] attempt, int[] lineKnown)
    {
        for (int i = 0; i < attempt.Length; i++)
        {
            if (lineKnown[i] != -1 && lineKnown[i] != attempt[i]) return false;
        }
        return true;
    }
}
