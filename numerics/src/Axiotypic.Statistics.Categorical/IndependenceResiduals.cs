// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

// The Pearson residuals of a two-way table from independence, and their singular value decomposition. Empty rows and
// columns are left out of both.
internal sealed class IndependenceResiduals
{
    private IndependenceResiduals(double[] values, Side rows, Side columns, double[] singularValues, int rank, int dimensions)
    {
        Values = values;
        Rows = rows;
        Columns = columns;
        SingularValues = singularValues;
        Rank = rank;
        Dimensions = dimensions;
    }

    // One row of the table after another.
    internal double[] Values { get; }

    internal Side Rows { get; }

    internal Side Columns { get; }

    // One for each dimension that a table with these rows and columns can have.
    internal double[] SingularValues { get; }

    internal int Rank { get; }

    // The number of dimensions to keep.
    internal int Dimensions { get; }

    internal double SumOfSquares => TensorPrimitives.Sum<double>(Rows.Squares);

    internal static IndependenceResiduals Create(CountTable table, MapOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);
        options.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        if (table.Axes.Count != 2)
        {
            throw new ArgumentException($"A map needs two axes, and the table has {table.Axes.Count}. Project can add up a larger " +
                "table over its other axes.", nameof(table));
        }

        for (var cell = 0; cell < table.Support.Length; cell++)
        {
            if (!table.Support[cell])
            {
                throw new ArgumentException($"Cell {cell} is impossible, but independence expects a positive count in every " +
                    "cell.", nameof(table));
            }
        }

        if (table.Total == 0)
            throw new ArgumentException("The table has no counts.", nameof(table));

        var rowTotals = table.Margin(table.Axes[0]);
        var columnTotals = table.Margin(table.Axes[1]);
        var activeRows = Active(table, rowTotals, "Row", options);
        var activeColumns = Active(table, columnTotals, "Column", options);
        var values = new double[activeRows.Length * activeColumns.Length];
        var rowSquares = new double[activeRows.Length];
        var columnSquares = new double[activeColumns.Length];
        for (var i = 0; i < activeRows.Length; i++)
        {
            for (var j = 0; j < activeColumns.Length; j++)
            {
                int row = activeRows[i], column = activeColumns[j];
                // The difference is exact. Nearly independent counts would lose their digits in binary64.
                var count = table.Counts[row * columnTotals.Length + column];
                var difference = (Int128)table.Total * count - (Int128)rowTotals[row] * columnTotals[column];
                var residual = (double)difference
                    / (Math.Sqrt(table.Total) * Math.Sqrt(rowTotals[row]) * Math.Sqrt(columnTotals[column]));
                values[i * activeColumns.Length + j] = residual;
                rowSquares[i] += residual * residual;
                columnSquares[j] += residual * residual;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(values, [activeRows.Length, activeColumns.Length]));
        cancellationToken.ThrowIfCancellationRequested();

        // The residuals in a row, times the square roots of the column totals, add up to zero. So do those in a column.
        // One dimension is therefore always empty, and its singular value is only rounding.
        var most = svd.SingularValues.Length - 1;
        var rank = Math.Min(svd.GetRank(options.RankTolerance), most);
        var dimensions = Math.Min(options.MaxDimensions ?? rank, rank);
        var left = svd.GetU();
        var right = svd.GetVT();
        var rowVectors = new double[activeRows.Length * dimensions];
        for (var i = 0; i < activeRows.Length; i++)
            left.RowSpan(i)[..dimensions].CopyTo(rowVectors.AsSpan(i * dimensions));
        var columnVectors = new double[activeColumns.Length * dimensions];
        for (var k = 0; k < dimensions; k++)
        {
            var vector = right.RowSpan(k);
            for (var j = 0; j < vector.Length; j++)
                columnVectors[j * dimensions + k] = vector[j];
        }

        return new IndependenceResiduals(values, new Side(rowTotals, activeRows, rowSquares, rowVectors),
            new Side(columnTotals, activeColumns, columnSquares, columnVectors), svd.SingularValues[..most].ToArray(), rank, dimensions);
    }

    private static int[] Active(CountTable table, long[] totals, string name, MapOptions options)
    {
        var active = new List<int>(totals.Length);
        for (var level = 0; level < totals.Length; level++)
        {
            if (totals[level] > 0)
                active.Add(level);
            else if (!options.OmitEmptyLevels)
            {
                throw new ArgumentException($"{name} {level} has no counts, so it has no profile. Set " +
                    $"{nameof(MapOptions.OmitEmptyLevels)} to leave it out.", nameof(table));
            }
        }

        return [.. active];
    }

    // Totals has every level. Active has the positions of the levels with counts. The others have an entry for each of
    // those: the sum of its squared residuals, and one row of the singular vectors to keep.
    internal sealed record Side(long[] Totals, int[] Active, double[] Squares, double[] Vectors);
}
