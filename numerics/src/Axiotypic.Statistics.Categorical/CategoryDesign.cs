// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

// Map the free coefficients to one row per logit. For adjacent odds, the rows are sums
// of successive contrasts against the final class. For cumulative odds the last row is unused
// and slopes enter with a minus sign, so that a positive slope favors higher classes.
internal sealed class CategoryDesign
{
    private readonly int[][]? _columns;
    private readonly double[] _origins;

    private CategoryDesign(CategoricalResponseSpec spec, int? reference, int[][]? columns,
        OrdinalConstraints? constraints, int rank)
    {
        Spec = spec;
        Reference = reference;
        _columns = columns;
        Constraints = constraints;
        Rank = rank;
        _origins = new double[rank];
    }

    internal CategoricalResponseSpec Spec { get; }
    internal int? Reference { get; }
    internal OrdinalConstraints? Constraints { get; }
    internal int Rank { get; }
    internal int Classes => Spec.Classes.LevelCount;
    internal bool Cumulative => Constraints is not null;
    internal bool Centered { get; private set; }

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

    // Move zero to the nearest end of a predictor's observed range when the
    // range excludes zero. This removes a large common offset without moving
    // small observations far from zero or giving empty profiles any influence.
    internal void Center(CancellationToken token)
    {
        var origins = new Dictionary<int, double>();
        foreach (var (_, slope, column) in ShiftableSlopes())
        {
            if (!origins.TryGetValue(column, out var origin))
            {
                var low = double.PositiveInfinity;
                var high = double.NegativeInfinity;
                for (var i = 0; i < Spec.Design.RowCount; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (Spec.Response.Trials[i] == 0)
                        continue;
                    var value = Spec.Design[i, column];
                    low = Math.Min(low, value);
                    high = Math.Max(high, value);
                }
                origin = Math.Clamp(0, low, high);
                origins.Add(column, origin);
            }
            _origins[slope] = origin;
            Centered |= origin != 0;
        }
    }

    // A translation is valid only if a free intercept can absorb it. Shared
    // ordered slopes shift every cut or adjacent pair by the same amount.
    private IEnumerable<(int Intercept, int Slope, int Column)> ShiftableSlopes()
    {
        var first = FirstSlope(Spec.Design);
        if (_columns != null)
        {
            if (first == 0)
                yield break;
            var index = 0;
            foreach (var columns in _columns)
            {
                var intercept = Array.IndexOf(columns, 0);
                if (intercept >= 0)
                    for (var j = 0; j < columns.Length; j++)
                        if (j != intercept)
                            yield return (index + intercept, index + j, columns[j]);
                index += columns.Length;
            }
            yield break;
        }

        var cuts = Classes - 1;
        var slope = cuts;
        for (var column = first; column < Spec.Design.ColumnCount; column++)
        {
            var separate = Constraints != null && Constraints.Columns.Contains(column);
            for (var cut = 0; cut < cuts; cut++)
                yield return (cut, separate ? slope + cut : slope, column);
            slope += separate ? cuts : 1;
        }
    }

    internal void Restore(double[] coefficients, double[] score, double[] information, double[] covariance)
    {
        foreach (var (intercept, slope, _) in ShiftableSlopes())
        {
            // Cumulative slopes multiply the origin minus the predictor.
            var origin = Cumulative ? -_origins[slope] : _origins[slope];
            if (origin == 0)
                continue;
            // b = B bCentered. Covariance transforms by B, while score and
            // information transform by the inverse transpose of B.
            coefficients[intercept] -= origin * coefficients[slope];
            score[slope] += origin * score[intercept];
            AddRowAndColumn(covariance, intercept, slope, -origin);
            AddRowAndColumn(information, slope, intercept, origin);
        }

        void AddRowAndColumn(double[] matrix, int target, int source, double scale)
        {
            var row = matrix.AsSpan(target * Rank, Rank);
            for (var j = 0; j < Rank; j++)
                row[j] += scale * matrix[source * Rank + j];
            row[target] += scale * row[source];
            for (var j = 0; j < Rank; j++)
                matrix[j * Rank + target] = row[j];
        }
    }

    internal void Fill(ReadOnlySpan<double> row, Span<double> basis) => Fill(row, _origins, basis);

    // The generic form also maps designs in whole numbers, without rounding.
    internal void Fill<T>(ReadOnlySpan<T> row, ReadOnlySpan<T> origins, Span<T> basis) where T : INumber<T>
    {
        basis.Clear();
        if (_columns != null)
        {
            var index = 0;
            for (var c = 0; c < Classes; c++)
                foreach (var column in _columns[c])
                {
                    basis[c * Rank + index] = row[column] - origins[index];
                    index++;
                }
            return;
        }

        var cuts = Classes - 1;
        for (var cut = 0; cut < cuts; cut++)
        {
            var block = basis.Slice(cut * Rank, Rank);
            block[cut] = T.One;
            var index = cuts;
            for (var j = FirstSlope(Spec.Design); j < row.Length; j++)
            {
                if (Constraints != null && Constraints.Columns.Contains(j))
                {
                    block[index + cut] = origins[index + cut] - row[j];
                    index += cuts;
                }
                else
                {
                    block[index] = Cumulative ? origins[index] - row[j] : row[j] - origins[index];
                    index++;
                }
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
