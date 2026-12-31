// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Checks the dependent totals and prepares log means in the model independently of the sweep tolerance.</summary>
internal static class MatrixConstraints
{
    internal static MatrixFitError? Prepare(SufficientStatistics problem, ReadOnlySpan<double> scales, int rank, Span<double> logs,
        CancellationToken cancellationToken)
    {
        var design = problem.Design;
        var (rows, columns) = (design.RowCount, design.ColumnCount);
        var checkStart = !problem.InitialCounts.IsEmpty && rank < rows;
        var reduceOffset = problem.InitialCounts.IsEmpty && problem.Offset is not null && NeedsReduction(logs);
        if (rank == columns && !checkStart && !reduceOffset)
            return null;

        // Reduce X to independent columns of the identity. Each remaining column then gives its own relation
        // between totals. Apply the same row operations to the log counts and offset, keeping the two separate
        // so that a large common offset cannot erase a difference between log counts.
        var work = new DoubleDouble[columns + (checkStart ? 2 : reduceOffset ? 1 : 0)][];
        var totals = new DoubleDouble[columns];
        for (var j = 0; j < columns; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            totals[j] = (DoubleDouble)problem.Targets[j] / scales[j];
            work[j] = new DoubleDouble[rows];
            for (var i = 0; i < rows; i++)
                work[j][i] = (DoubleDouble)design[i, j] / scales[j];
        }

        var logScale = 1.0;
        if (checkStart || reduceOffset)
        {
            work[columns] = new DoubleDouble[rows];
            for (var i = 0; i < rows; i++)
                work[columns][i] = problem.Offset?.Values[i] ?? 0;
        }

        if (checkStart)
        {
            work[columns + 1] = new DoubleDouble[rows];
            for (var i = 0; i < rows; i++)
            {
                work[columns + 1][i] = logs[i];
                logScale = Math.Max(logScale, Math.Abs(logs[i]));
            }
        }

        var row = Enumerable.Range(0, rows).ToArray();
        if (!Eliminate(work, totals, row, rank, cancellationToken))
            return MatrixFitError.NumericalFailure;

        for (var j = rank; j < columns; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var difference = totals[j];
            var scale = Math.Abs(difference.High);
            for (var k = 0; k < rank; k++)
            {
                var term = work[j][row[k]] * totals[k];
                difference -= term;
                scale = Math.Max(scale, Math.Abs(term.High));
            }

            if (!(Math.Abs(difference.High) <= DesignRank.DefaultTolerance * scale))
                return MatrixFitError.IncompatibleTargets;
        }

        if (checkStart)
        {
            for (var i = rank; i < rows; i++)
            {
                var difference = work[columns + 1][row[i]] - work[columns][row[i]];
                if (!(Math.Abs(difference.High) <= DesignRank.DefaultTolerance * logScale))
                    return MatrixFitError.InvalidStart;
            }
        }
        else if (reduceOffset && !StoreOffset(logs, work[columns], row, rank))
            return MatrixFitError.NumericalFailure;

        return null;
    }

    // For margins on an incomplete table the basis has independent indicator columns, already at unit scale.
    internal static bool ReduceOffset(DesignMatrix basis, Span<double> logs, CancellationToken cancellationToken)
    {
        var (rows, rank) = (basis.RowCount, basis.ColumnCount);
        if (rank == rows)
        {
            logs.Clear();
            return true;
        }

        var work = new DoubleDouble[rank + 1][];
        for (var j = 0; j <= rank; j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            work[j] = new DoubleDouble[rows];
            for (var i = 0; i < rows; i++)
                work[j][i] = j == rank ? logs[i] : basis[i, j];
        }

        var row = Enumerable.Range(0, rows).ToArray();
        return Eliminate(work, new DoubleDouble[rank], row, rank, cancellationToken) && StoreOffset(logs, work[rank], row, rank);
    }

    // Subtract the combination of columns that agrees with the offset on the pivot rows. The other
    // rows now hold the remaining offset, so small updates no longer disappear into a large common term.
    private static bool StoreOffset(Span<double> logs, DoubleDouble[] offset, int[] row, int rank)
    {
        for (var i = 0; i < row.Length; i++)
            logs[row[i]] = i < rank ? 0 : offset[row[i]].High;
        return !NeedsReduction(logs);
    }

    // At this spacing a single update can lose more than the default tolerance on the log scale.
    internal static bool NeedsReduction(ReadOnlySpan<double> logs, CellMask? support = null)
    {
        for (var i = 0; i < logs.Length; i++)
        {
            var size = Math.Abs(logs[i]);
            if (!(Math.BitIncrement(size) - size <= IpfOptions.DefaultTolerance) && (support is null || support[i]))
                return true;
        }

        return false;
    }

    // Gauss-Jordan elimination with complete pivoting within the design only. The SVD has already determined the rank.
    private static bool Eliminate(DoubleDouble[][] work, DoubleDouble[] totals, int[] row, int rank, CancellationToken cancellationToken)
    {
        for (var k = 0; k < rank; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Pivot(work, totals, row, k))
                return false;
        }
        return true;
    }

    private static bool Pivot(DoubleDouble[][] work, DoubleDouble[] totals, int[] row, int k)
    {
        double largest = 0;
        int pivotRow = k, pivotColumn = k;
        for (var j = k; j < totals.Length; j++)
        {
            for (var i = k; i < row.Length; i++)
            {
                var size = Math.Abs(work[j][row[i]].High);
                if (size > largest)
                    (largest, pivotRow, pivotColumn) = (size, i, j);
            }
        }

        if (largest == 0 || !double.IsFinite(largest))
            return false;
        (row[k], row[pivotRow]) = (row[pivotRow], row[k]);
        (work[k], work[pivotColumn]) = (work[pivotColumn], work[k]);
        (totals[k], totals[pivotColumn]) = (totals[pivotColumn], totals[k]);
        var (r, pivot) = (row[k], work[k]);
        for (var j = k + 1; j < work.Length; j++)
        {
            var other = work[j];
            if (other[r].High == 0)
                continue;
            var factor = other[r] / pivot[r];
            for (var i = 0; i < row.Length; i++)
            {
                if (i == r)
                    continue;
                var entry = other[i];
                var difference = entry - (factor * pivot[i]);
                // A canceled coefficient can leave a few units of roundoff in the 106-bit arithmetic.
                // Compare only with this entry, never with a total or the size of a different column.
                other[i] = j < totals.Length && Math.Abs(difference.High) <= Math.ScaleB(Math.Abs(entry.High), -100)
                    ? 0
                    : difference;
            }

            other[r] = factor;
        }

        return true;
    }
}
