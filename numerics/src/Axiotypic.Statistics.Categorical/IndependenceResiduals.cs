// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

// The Pearson residuals of a two-way table from independence, and their singular value decomposition. Empty rows and
// columns are left out of both. The table can also be the indicator matrix of several factors. Each factor then has its own
// block of columns.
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

    internal double SumOfSquares => PinnedPrimitives.Sum<double>(Rows.Squares);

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

        // Even a map with one active level on each side needs the full margins and result layout.
        var rows = table.Axes[0].LevelCount;
        var columns = table.Axes[1].LevelCount;
        var minimum = options.OmitEmptyLevels
            ? Estimate(rows, columns, 1, 1, options.MaxDimensions)
            : Estimate(rows, columns, rows, columns, options.MaxDimensions);
        CheckBudget(minimum, options, nameof(table));

        var rowTotals = table.Margin(table.Axes[0]);
        var columnTotals = table.Margin(table.Axes[1]);
        var activeRows = Active(table, rowTotals, "Row", options);
        var activeColumns = Active(table, columnTotals, "Column", options);
        return Create((row, column) => table.Counts[row * columnTotals.Length + column], table.Total, rowTotals, activeRows,
            columnTotals, activeColumns, [0], options, nameof(table), cancellationToken);
    }

    /// <summary>Decomposes the residuals of a table whose totals are known.</summary>
    /// <param name="count">Returns the count for a row and a column.</param>
    /// <param name="total">The sum of all counts.</param>
    /// <param name="rowTotals">The total of each row.</param>
    /// <param name="activeRows">The rows with counts.</param>
    /// <param name="columnTotals">The total of each column.</param>
    /// <param name="activeColumns">The columns with counts.</param>
    /// <param name="blocks">The position in <paramref name="activeColumns"/> where each block starts. In every row, each block
    /// has the same share of the counts.</param>
    /// <param name="options">The controls, which are valid.</param>
    /// <param name="parameter">The caller's parameter to name if the map is too large.</param>
    /// <param name="cancellationToken">A token that can stop the work before and after the decomposition.</param>
    internal static IndependenceResiduals Create(Func<int, int, long> count, long total, long[] rowTotals, int[] activeRows,
        long[] columnTotals, int[] activeColumns, int[] blocks, MapOptions options, string parameter,
        CancellationToken cancellationToken)
    {
        var bytes = Estimate(rowTotals.Length, columnTotals.Length, activeRows.Length, activeColumns.Length, options.MaxDimensions,
            blocks.Length);
        CheckBudget(bytes, options, parameter);

        var values = new double[activeRows.Length * activeColumns.Length];
        var rowSquares = new double[activeRows.Length];
        var columnSquares = new double[activeColumns.Length];
        for (var i = 0; i < activeRows.Length; i++)
        {
            for (var j = 0; j < activeColumns.Length; j++)
            {
                int row = activeRows[i], column = activeColumns[j];
                // The difference is exact. Nearly independent counts would lose their digits in binary64.
                var difference = (Int128)total * count(row, column) - (Int128)rowTotals[row] * columnTotals[column];
                var residual = (double)difference
                    / (Math.Sqrt(total) * Math.Sqrt(rowTotals[row]) * Math.Sqrt(columnTotals[column]));
                values[i * activeColumns.Length + j] = residual;
                rowSquares[i] += residual * residual;
                columnSquares[j] += residual * residual;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        // The residuals of a row in one block, times the square roots of the column totals, add up to zero. So do those in a
        // column. One direction for the rows, and one for each block, therefore has a singular value of zero. The
        // decomposition would mix it with a dimension that is almost as small. So turn the rows and each block to put this
        // direction on the first axis, and decompose only the rest.
        var rowRoots = Roots(rowTotals, activeRows);
        var columnRoots = new double[activeColumns.Length];
        for (var block = 0; block < blocks.Length; block++)
            Roots(columnTotals, activeColumns[Block(block)]).CopyTo(columnRoots.AsSpan(Block(block)));
        int height = activeRows.Length - 1, width = activeColumns.Length - blocks.Length;
        if (height == 0 || width == 0)
        {
            return new IndependenceResiduals(values, new Side(rowTotals, activeRows, rowSquares, [], []),
                new Side(columnTotals, activeColumns, columnSquares, [], []), [], 0, 0);
        }

        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(Turn(values, rowRoots, columnRoots, blocks), [height, width]));
        cancellationToken.ThrowIfCancellationRequested();

        var rank = svd.GetRank(options.RankTolerance);
        var dimensions = Math.Min(options.MaxDimensions ?? rank, rank);
        var left = svd.GetU();
        var right = svd.GetVT();
        var rowVectors = new double[activeRows.Length * dimensions];
        for (var i = 0; i < height; i++)
            left.RowSpan(i)[..dimensions].CopyTo(rowVectors.AsSpan((i + 1) * dimensions));
        var columnVectors = new double[activeColumns.Length * dimensions];
        for (var k = 0; k < dimensions; k++)
        {
            var vector = right.RowSpan(k);
            for (int j = 0, block = 0, next = 0; j < activeColumns.Length; j++)
            {
                if (block < blocks.Length && blocks[block] == j)
                    block++;
                else
                    columnVectors[j * dimensions + k] = vector[next++];
            }
        }

        TurnBack(rowVectors, rowRoots, dimensions);
        for (var block = 0; block < blocks.Length; block++)
        {
            var (start, length) = Block(block).GetOffsetAndLength(activeColumns.Length);
            TurnBack(columnVectors.AsSpan(start * dimensions, length * dimensions), columnRoots.AsSpan(start, length), dimensions);
        }

        var rowProducts = new double[rowVectors.Length];
        var columnProducts = new double[columnVectors.Length];
        for (var i = 0; i < activeRows.Length; i++)
        {
            var vector = rowVectors.AsSpan(i * dimensions, dimensions);
            var products = rowProducts.AsSpan(i * dimensions, dimensions);
            for (var j = 0; j < activeColumns.Length; j++)
            {
                var residual = values[i * activeColumns.Length + j];
                var other = columnProducts.AsSpan(j * dimensions, dimensions);
                PinnedPrimitives.MultiplyAdd(columnVectors.AsSpan(j * dimensions, dimensions), residual, products, products);
                PinnedPrimitives.MultiplyAdd(vector, residual, other, other);
            }
        }

        return new IndependenceResiduals(values, new Side(rowTotals, activeRows, rowSquares, rowVectors, rowProducts),
            new Side(columnTotals, activeColumns, columnSquares, columnVectors, columnProducts), svd.SingularValues.ToArray(), rank,
            dimensions);

        Range Block(int block) => blocks[block]..(block + 1 < blocks.Length ? blocks[block + 1] : activeColumns.Length);
    }

    private static void CheckBudget(long bytes, MapOptions options, string parameter)
    {
        if (bytes > options.MaxWorkspaceBytes)
        {
            throw new ArgumentException($"The map needs an estimated {bytes} bytes, and {nameof(MapOptions.MaxWorkspaceBytes)} " +
                $"is {options.MaxWorkspaceBytes}.", parameter);
        }
    }

    // The bytes in the arrays that a map can need, before the rank is known. Like TableWorkspace, this adds arrays from
    // different phases and leaves out the overhead of objects.
    internal static long Estimate(long rows, long columns, long activeRows, long activeColumns, int? maxDimensions,
        int blocks = 1)
    {
        Int128 shorter = Math.Min(activeRows - 1, activeColumns - blocks), longer = Math.Max(activeRows - 1, activeColumns - blocks);
        var dimensions = Int128.Min(maxDimensions ?? shorter, shorter);
        // SvdFactorization copies the matrix and keeps the rotations. If one side has at least twice the length of the
        // other, it also rents four squares and two strips. The pool can round each up to twice its length.
        var decomposition = longer * shorter + shorter * shorter;
        if (longer >= 2 * shorter)
        {
            var strip = Int128.Min(longer, Math.Max(64, (long)Math.Ceiling(Math.Sqrt((double)longer))));
            decomposition += 2 * (4 * shorter * shorter + 2 * strip * shorter);
        }

        // The residuals, those turned, and the residuals in the result of a map.
        var residuals = (Int128)activeRows * activeColumns + longer * shorter + (Int128)rows * columns;
        // Copies of the vectors of the decomposition, then vectors and products for each level with counts, and the four
        // matrices of Coordinates.
        var vectors = (longer + shorter) * shorter + 2 * (activeRows + activeColumns) * dimensions
            + 4 * (rows + columns) * dimensions;
        // Totals, positions, square roots, sums of squares, masses, distances and singular values.
        return (long)Int128.Min(sizeof(double) * (decomposition + residuals + vectors + 8 * (rows + columns)), long.MaxValue);
    }

    // The square roots of the shares of some levels in their sum. Their squares add up to 1.
    private static double[] Roots(long[] totals, int[] levels)
    {
        double sum = levels.Sum(level => totals[level]);
        return Array.ConvertAll(levels, level => Math.Sqrt(totals[level] / sum));
    }

    // A reflection takes the unit vector w to its first axis: I - (w + e)(w + e)ᵀ / (1 + w₀), where e is that axis. This
    // applies one to the rows and one to each block of columns. It leaves out the first row, and the first column of each
    // block, which are zero in the result. The first row of the residuals replaces the product of all rows with w + e,
    // because their product with w is zero. So does the first column of a block.
    private static double[] Turn(double[] values, double[] rowRoots, double[] columnRoots, int[] blocks)
    {
        int width = columnRoots.Length, next = 0;
        var turned = new double[(rowRoots.Length - 1) * (width - blocks.Length)];
        for (var i = 1; i < rowRoots.Length; i++)
        {
            var rowShare = rowRoots[i] / (1 + rowRoots[0]);
            double first = 0, scale = 0;
            for (int j = 0, block = 0; j < width; j++)
            {
                var value = values[i * width + j] - rowShare * values[j];
                if (block < blocks.Length && blocks[block] == j)
                {
                    (first, scale) = (value, 1 + columnRoots[j]);
                    block++;
                }
                else
                {
                    turned[next++] = value - columnRoots[j] / scale * first;
                }
            }
        }

        return turned;
    }

    // Applies the same reflection to vectors, one in each column, whose entries on the first axis are zero.
    private static void TurnBack(Span<double> vectors, ReadOnlySpan<double> roots, int dimensions)
    {
        var first = vectors[..dimensions];
        for (var i = 1; i < roots.Length; i++)
            PinnedPrimitives.MultiplyAdd(vectors.Slice(i * dimensions, dimensions), -roots[i], first, first);
        for (var i = 1; i < roots.Length; i++)
        {
            var vector = vectors.Slice(i * dimensions, dimensions);
            PinnedPrimitives.MultiplyAdd(first, roots[i] / (1 + roots[0]), vector, vector);
        }
    }

    private static int[] Active(CountTable table, long[] totals, string name, MapOptions options)
    {
        var active = new int[options.OmitEmptyLevels ? totals.Length - totals.AsSpan().Count(0L) : totals.Length];
        var next = 0;
        for (var level = 0; level < totals.Length; level++)
        {
            if (totals[level] > 0)
                active[next++] = level;
            else if (!options.OmitEmptyLevels)
            {
                throw new ArgumentException($"{name} {level} has no counts, so it has no profile. Set " +
                    $"{nameof(MapOptions.OmitEmptyLevels)} to leave it out.", nameof(table));
            }
        }

        return active;
    }

    // Totals has every level. Active has the positions of the levels with counts. The others have an entry for each of
    // those: the sum of its squared residuals, one row of the singular vectors to keep, and the products of its residuals
    // with the vectors of the other side. Exactly, a product is the vector times the singular value. It keeps its digits
    // for a level with small residuals, and the vector keeps its weighted mean of zero.
    internal sealed record Side(long[] Totals, int[] Active, double[] Squares, double[] Vectors, double[] Products);
}
