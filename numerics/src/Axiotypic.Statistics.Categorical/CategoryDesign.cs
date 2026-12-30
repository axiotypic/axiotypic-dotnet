// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

// Map the free coefficients to one row per logit. For adjacent odds, the rows are sums
// of successive contrasts against the final class. For cumulative odds the last row is unused.
internal sealed class CategoryDesign
{
    private readonly int[][]? _columns;

    private CategoryDesign(CategoricalResponseSpec spec, int? reference, int[][]? columns,
        OrdinalConstraints? constraints, int rank)
    {
        Spec = spec;
        Reference = reference;
        _columns = columns;
        Constraints = constraints;
        Rank = rank;
    }

    internal CategoricalResponseSpec Spec { get; }
    internal int? Reference { get; }
    internal OrdinalConstraints? Constraints { get; }
    internal int Rank { get; }
    internal int Classes => Spec.Classes.LevelCount;
    internal bool Cumulative => Constraints is not null;

    internal static int FirstSlope(DesignMatrix design) =>
        design.Schema.Terms[0].Kind == TermKind.Intercept ? 1 : 0;

    // An empty class can be suppressed by lowering its intercept, or by raising
    // every observed class together. A restricted design may allow neither move.
    internal bool AbsenceSeparates(ReadOnlySpan<long> totals)
    {
        if (_columns == null)
            return true; // Ordered models always have a free intercept at each cut.
        if (FirstSlope(Spec.Design) == 0)
            return false;

        var canRaiseObserved = true;
        for (var c = 0; c < Classes; c++)
        {
            var free = _columns[c].Contains(0);
            if (totals[c] == 0 && free)
                return true;
            if (totals[c] > 0 && !free)
                canRaiseObserved = false;
        }
        return canRaiseObserved;
    }

    internal static CategoryDesign Nominal(CategoricalResponseSpec spec, int referenceClass, IReadOnlyList<int[]>? classColumns)
    {
        var k = spec.Classes.LevelCount;
        ArgumentOutOfRangeException.ThrowIfNegative(referenceClass);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(referenceClass, k);
        var width = spec.Design.ColumnCount;
        if (classColumns != null && classColumns.Count != k)
            throw new ArgumentException("Supply one column list per class.", nameof(classColumns));

        CheckSize(k, classColumns == null ? (long)(k - 1) * width : 1);
        var all = Enumerable.Range(0, width).ToArray();
        var columns = new int[k][];
        var rank = 0;
        for (var i = 0; i < k; i++)
        {
            if (classColumns == null)
                columns[i] = i == referenceClass ? [] : all;
            else
            {
                var selected = classColumns[i];
                if (selected == null || selected.Length > width || (i == referenceClass && selected.Length != 0))
                    throw new ArgumentException("Supply valid columns and leave the reference empty.", nameof(classColumns));
                CheckSize(k, (long)rank + selected.Length);
                columns[i] = [.. selected];
                if (columns[i].Any(j => j < 0 || j >= width) || columns[i].Distinct().Count() != selected.Length)
                    throw new ArgumentException("Supply distinct positions in the design.", nameof(classColumns));
            }
            rank += columns[i].Length;
        }
        if (rank == 0)
            throw new ArgumentException("Select at least one coefficient.", nameof(classColumns));
        return new CategoryDesign(spec, referenceClass, columns, null, rank);
    }

    internal static CategoryDesign Ordered(CategoricalResponseSpec spec, OrdinalConstraints? constraints)
    {
        var k = spec.Classes.LevelCount;
        var rank = (k - 1L) + spec.Design.ColumnCount - FirstSlope(spec.Design)
            + (k - 2L) * (constraints?.Columns.Length ?? 0);
        CheckSize(k, rank);
        return new CategoryDesign(spec, null, null, constraints, (int)rank);
    }

    private static void CheckSize(int classes, long rank)
    {
        // Design for one profile, score, trial vectors, information, scaled factor and inverse.
        if (rank > 4096 || sizeof(double) * (8 * rank * rank + classes * (rank + 12) + 20 * rank)
            > LogLinearOptions.DefaultMaxWorkspaceBytes)
            throw new ArgumentException("The joint fit needs more than 256 MiB of dense workspace.");
    }

    internal void Fill(ReadOnlySpan<double> row, Span<double> basis)
    {
        basis.Clear();
        if (_columns != null)
        {
            var index = 0;
            for (var c = 0; c < Classes; c++)
                foreach (var column in _columns[c])
                    basis[c * Rank + index++] = row[column];
            return;
        }

        var cuts = Classes - 1;
        for (var cut = 0; cut < cuts; cut++)
        {
            var block = basis.Slice(cut * Rank, Rank);
            block[cut] = 1;
            var index = cuts;
            for (var j = FirstSlope(Spec.Design); j < row.Length; j++)
            {
                if (Constraints != null && Constraints.Columns.Contains(j))
                {
                    block[index + cut] = row[j];
                    index += cuts;
                }
                else
                    block[index++] = row[j];
            }
        }
        if (!Cumulative)
            for (var c = cuts - 2; c >= 0; c--)
                for (var j = 0; j < Rank; j++)
                    basis[c * Rank + j] += basis[(c + 1) * Rank + j];
    }

    internal void CheckRows(DesignMatrix rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Schema != Spec.Design.Schema || rows.Missing.Count != 0)
            throw new ArgumentException("Supply complete rows from the training schema.", nameof(rows));
        if (Constraints?.Domain is not { } domain || rows == domain || rows == Spec.Design)
            return;

        for (var i = 0; i < rows.RowCount; i++)
            if (!Contains(domain, rows.RowSpan(i)) && !Contains(Spec.Design, rows.RowSpan(i)))
                throw new ArgumentException($"Row {i} is outside the prediction domain.", nameof(rows));

        static bool Contains(DesignMatrix design, ReadOnlySpan<double> row)
        {
            for (var i = 0; i < design.RowCount; i++)
                if (row.SequenceEqual(design.RowSpan(i)))
                    return true;
            return false;
        }
    }
}
