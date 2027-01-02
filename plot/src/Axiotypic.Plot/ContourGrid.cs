// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.Plot;

/// <summary>Values at each pair of an x position and a y position, with a row for each y and a column for each x.</summary>
/// <remarks>
/// It holds its own copy of everything, so threads can share one. A value that is not finite is missing and is stored as NaN.
/// A position has one index, counted along the first row, then the second and so on. Two grids are equal when they have equal
/// positions, equal values and the same missing ones.
/// </remarks>
internal sealed record ContourGrid
{
    private ContourGrid(ImmutableArray<double> x, ImmutableArray<double> y, double[] values)
    {
        X = Column.Share(x);
        Y = Column.Share(y);
        int? lowest = null, highest = null;
        for (var i = 0; i < values.Length; i++)
        {
            if (!double.IsFinite(values[i]))
            {
                values[i] = double.NaN;
                continue;
            }

            lowest = lowest is { } low && values[low] <= values[i] ? lowest : i;
            highest = highest is { } high && values[high] >= values[i] ? highest : i;
        }

        Lowest = lowest;
        Highest = highest;
        Values = Column.Share(ImmutableCollectionsMarshal.AsImmutableArray(values));
    }

    public Column<double> X { get; }

    public Column<double> Y { get; }

    public Column<double> Values { get; }

    /// <summary>Gets the index of the lowest value, or null when all are missing. Of equal values it is the first.</summary>
    public int? Lowest { get; }

    /// <summary>Gets the index of the highest value, or null when all are missing. Of equal values it is the first.</summary>
    public int? Highest { get; }

    /// <summary>Copies positions and a matrix, even if the matrix skips or repeats storage.</summary>
    /// <param name="x">The position of each column.</param>
    /// <param name="y">The position of each row.</param>
    /// <param name="values">The value at row i and column j belongs to the i-th y and the j-th x.</param>
    /// <exception cref="ArgumentException">
    /// There are fewer than two positions along a side, they do not increase or one is not finite. The tensor has another shape
    /// or too many values.
    /// </exception>
    public static ContourGrid Copy(ReadOnlySpan<double> x, ReadOnlySpan<double> y, in ReadOnlyTensorSpan<double> values)
    {
        CheckPositions(x, nameof(x));
        CheckPositions(y, nameof(y));
        if (values.Rank != 2)
        {
            throw new ArgumentException($"The tensor has {values.Rank} dimensions. Give it a row for each y and a column for each x.", nameof(values));
        }

        var (rows, columns) = (values.Lengths[0], values.Lengths[1]);
        if (rows != y.Length || columns != x.Length)
        {
            throw new ArgumentException(
                $"The tensor has {rows} rows and {columns} columns. It needs a row for each of the {y.Length} y positions and a column "
                + $"for each of the {x.Length} x positions.",
                nameof(values));
        }

        // A tensor that repeats its storage can be larger than any array.
        if (!Fits(x.Length, y.Length))
        {
            throw new ArgumentException("The tensor has too many values.", nameof(values));
        }

        var copy = new double[x.Length * y.Length];
        values.FlattenTo(copy);
        return new([.. x], [.. y], copy);
    }

    /// <summary>Samples a function at equally spaced positions, including both ends of each domain.</summary>
    /// <remarks>
    /// Calls the function once per position before returning, for each x at the first y, then at the second y and so on. Exceptions
    /// propagate. A nonfinite result is a missing value.
    /// </remarks>
    /// <param name="function">Takes x and y.</param>
    /// <param name="x">The first and the last x position.</param>
    /// <param name="y">The first and the last y position.</param>
    /// <param name="xCount">The number of x positions.</param>
    /// <param name="yCount">The number of y positions.</param>
    /// <exception cref="ArgumentNullException">The function is null.</exception>
    /// <exception cref="ArgumentException">A domain needs two different finite endpoints.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A count is below two or makes two positions round to the same double, or the grid has too many positions.
    /// </exception>
    public static ContourGrid Sample(Func<double, double, double> function, Range<double> x, Range<double> y, int xCount, int yCount)
    {
        ArgumentNullException.ThrowIfNull(function);

        // Check both counts and their product before either list of positions takes any memory.
        ArgumentOutOfRangeException.ThrowIfLessThan(xCount, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(yCount, 2);
        if (!Fits(xCount, yCount))
        {
            throw new ArgumentOutOfRangeException(nameof(yCount), yCount, $"A grid with {xCount} columns cannot have so many rows.");
        }

        var across = SamplePositions.Create(x, xCount, nameof(x), nameof(xCount));
        var up = SamplePositions.Create(y, yCount, nameof(y), nameof(yCount));
        var values = new double[xCount * yCount];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = function(across[i % xCount], up[i / xCount]);
        }

        return new(across, up, values);
    }

    /// <summary>Returns the indices of the missing values.</summary>
    public ImmutableArray<int> FindMissing(PreparationCancellation cancellation = default)
    {
        if (!Values.HasMissing)
        {
            return [];
        }

        return [.. Enumerable.Range(0, Values.Values.Length).Where(i =>
        {
            cancellation.Check();
            return !Values.IsValid(i);
        })];
    }

    // The tracer numbers the sides of the cells, and there are almost two for each position.
    private static bool Fits(int columns, int rows) => (long)columns * rows <= Array.MaxLength / 2;

    private static void CheckPositions(ReadOnlySpan<double> positions, string name)
    {
        if (positions.Length < 2)
        {
            throw new ArgumentException("Give at least two positions.", name);
        }

        for (var i = 0; i < positions.Length; i++)
        {
            if (!double.IsFinite(positions[i]) || (i > 0 && positions[i] <= positions[i - 1]))
            {
                throw new ArgumentException($"Give finite positions in strictly increasing order. Check position {i}.", name);
            }
        }
    }
}
