// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Checks the dependent totals and any supplied starting counts independently of the sweep tolerance.</summary>
internal static class MatrixConstraints
{
    internal static MatrixFitError? Check(SufficientStatistics problem, ReadOnlySpan<double> scales, int rank,
        CancellationToken cancellationToken)
    {
        var design = problem.Design;
        var (rows, columns) = (design.RowCount, design.ColumnCount);
        var checkStart = !problem.InitialCounts.IsEmpty && rank < rows;
        if (rank == columns && !checkStart)
            return null;

        // Reduce X to independent columns of the identity. Each remaining column then gives its own relation
        // between totals. Apply the same row operations to the log counts and offset, keeping the two separate
        // so that a large common offset cannot erase a difference between log counts.
        var work = new DoubleDouble[columns + (checkStart ? 2 : 0)][];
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
        if (checkStart)
        {
            work[columns] = new DoubleDouble[rows];
            work[columns + 1] = new DoubleDouble[rows];
            for (var i = 0; i < rows; i++)
            {
                var log = Math.Log(problem.InitialCounts[i]);
                work[columns][i] = log;
                work[columns + 1][i] = problem.Offset?.Values[i] ?? 0;
                logScale = Math.Max(logScale, Math.Abs(log));
            }
        }

        var row = Enumerable.Range(0, rows).ToArray();
        for (var k = 0; k < rank; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Eliminate(work, totals, row, k))
                return MatrixFitError.NumericalFailure;
        }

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
                var difference = work[columns][row[i]] - work[columns + 1][row[i]];
                if (!(Math.Abs(difference.High) <= DesignRank.DefaultTolerance * logScale))
                    return MatrixFitError.InvalidStart;
            }
        }

        return null;
    }

    // Gauss-Jordan elimination with complete pivoting within the design only. The SVD has already determined the rank.
    private static bool Eliminate(DoubleDouble[][] work, DoubleDouble[] totals, int[] row, int k)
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
                if (i != r)
                    other[i] -= factor * pivot[i];
            }

            other[r] = factor;
        }

        return true;
    }
}
