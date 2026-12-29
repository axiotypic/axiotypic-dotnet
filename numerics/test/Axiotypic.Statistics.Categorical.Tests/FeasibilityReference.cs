// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical.Tests;

/// <summary>Finds the cells that can be positive by trying every set of cells. It uses no simplex method.</summary>
internal static class FeasibilityReference
{
    /// <summary>Gets one column of zeros and ones for each cell. Each row is a total over some of the axes.</summary>
    internal static long[][] Columns(int[] levels, params int[][] margins)
    {
        var columns = new long[levels.Aggregate((a, b) => a * b)][];
        for (var cell = 0; cell < columns.Length; cell++)
        {
            var (place, rest) = (new int[levels.Length], cell);
            for (var axis = levels.Length - 1; axis >= 0; axis--)
                (rest, place[axis]) = Math.DivRem(rest, levels[axis]);
            columns[cell] = [.. margins.SelectMany(margin =>
            {
                var totals = new long[margin.Aggregate(1, (size, axis) => size * levels[axis])];
                totals[margin.Aggregate(0, (index, axis) => (index * levels[axis]) + place[axis])] = 1;
                return totals;
            })];
        }

        return columns;
    }

    internal static FeasibilityProblem Problem(long[][] columns, long[] targets) =>
        new([.. columns.Select(column => column.Select((value, row) => (row, value)).Where(entry => entry.value != 0).ToArray())], targets);

    internal static long[] Totals(long[][] columns, long[] counts) =>
        [.. Enumerable.Range(0, columns[0].Length).Select(row => columns.Select((column, cell) => column[row] * counts[cell]).Sum())];

    /// <summary>Gets the cells that can be positive, as bits, or null if there is no solution.</summary>
    /// <remarks>
    /// The solutions form a bounded region, so each is an average of corners. A corner is a solution that is unique among
    /// those with zeros in the same cells.
    /// </remarks>
    internal static int? Solve(long[][] columns, long[] targets)
    {
        int? possible = null;
        var opposite = Array.ConvertAll(targets, value => -value);
        for (var set = 0; set < 1 << columns.Length; set++)
        {
            var kernel = Kernel([.. columns.Where((_, cell) => (set >> cell & 1) == 1), opposite]);
            if (kernel is not null && (Array.TrueForAll(kernel, value => value > 0) || Array.TrueForAll(kernel, value => value < 0)))
                possible = (possible ?? 0) | set;
        }

        return possible;
    }

    /// <summary>Gets the smallest changes that keep every total, as the cells that go up and those that go down.</summary>
    /// <remarks>
    /// Every change that keeps the totals is a sum of these, with no cell going up in one and down in another. See
    /// Rockafellar (1969), The elementary vectors of a subspace of R^N.
    /// </remarks>
    internal static (int Up, int Down)[] Changes(long[][] columns)
    {
        var changes = new List<(int, int)>();
        for (var set = 1; set < 1 << columns.Length; set++)
        {
            int[] cells = [.. Enumerable.Range(0, columns.Length).Where(cell => (set >> cell & 1) == 1)];
            if (Kernel([.. cells.Select(cell => columns[cell])]) is not { } kernel || kernel.Contains(0))
                continue;
            var up = cells.Where((_, i) => kernel[i] > 0).Sum(cell => 1 << cell);
            changes.Add((up, set & ~up));
            changes.Add((set & ~up, up));
        }

        return [.. changes];
    }

    /// <summary>Gets the cells that can be positive if the cells of a set are positive in the data.</summary>
    internal static int Extend((int Up, int Down)[] changes, int positive)
    {
        var possible = positive;
        foreach (var (up, down) in changes)
        {
            if ((down & ~positive) == 0)
                possible |= up;
        }

        return possible;
    }

    // The weights that make the columns add up to zero, if they are unique up to a factor. Otherwise null.
    private static long[]? Kernel(long[][] columns)
    {
        var (rows, scale) = (columns[0].Length, 1L);
        var values = columns.Select(column => (long[])column.Clone()).ToArray();
        var pivots = new List<int>();
        var free = -1;
        for (var j = 0; j < columns.Length; j++)
        {
            var row = pivots.Count;
            while (row < rows && values[j][row] == 0)
                row++;
            if (row == rows)
            {
                if (free >= 0)
                    return null;
                free = j;
                continue;
            }

            var next = pivots.Count;
            foreach (var column in values)
                (column[row], column[next]) = (column[next], column[row]);
            var pivot = values[j][next];
            for (var i = 0; i < rows; i++)
            {
                var factor = values[j][i];
                for (var k = 0; k < columns.Length && i != next; k++)
                    values[k][i] = checked((values[k][i] * pivot) - (factor * values[k][next])) / scale;
            }

            scale = pivot;
            pivots.Add(j);
        }

        if (free < 0)
            return null;
        var kernel = new long[columns.Length];
        kernel[free] = scale;
        for (var i = 0; i < pivots.Count; i++)
            kernel[pivots[i]] = -values[free][i];
        return kernel;
    }
}
