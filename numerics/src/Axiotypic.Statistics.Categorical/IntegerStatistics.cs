// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Sums of the counts in a table, each with one whole-number weight for every cell.</summary>
/// <remarks>
/// A margin total is a sum with weights of one and zero. A trend is a sum with the scores of the cells as weights. Whole
/// numbers make it certain whether two tables have the same value, so there is no version for floating-point weights.
/// </remarks>
public sealed class IntegerStatistics
{
    private readonly long[] _coefficients;
    private readonly long[] _multipliers;

    private IntegerStatistics(int cellCount, long[] coefficients, long[]? multipliers = null)
    {
        CellCount = cellCount;
        Count = coefficients.Length / cellCount;
        _coefficients = coefficients;
        if (multipliers is null)
        {
            multipliers = new long[Count];
            Array.Fill(multipliers, 1);
        }

        _multipliers = multipliers;
    }

    /// <summary>Gets the number of statistics.</summary>
    public int Count { get; }

    /// <summary>Gets the number of cells in the full table, including impossible ones.</summary>
    public int CellCount { get; }

    /// <summary>Gets the number that multiplied each statistic to make its weights whole. One if they were whole.</summary>
    /// <remarks>Divide a value by this to return to the original scale.</remarks>
    public ReadOnlySpan<long> Multipliers => _multipliers;

    /// <summary>Copies whole-number weights.</summary>
    /// <param name="cellCount">The number of cells in the full table.</param>
    /// <param name="coefficients">One weight for each cell in table order, for one statistic after another.</param>
    /// <exception cref="ArgumentException">The number of weights is not a positive multiple of the number of cells.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of cells is not positive.</exception>
    public static IntegerStatistics Create(int cellCount, ReadOnlySpan<long> coefficients)
    {
        CheckShape(cellCount, coefficients.Length, nameof(coefficients));
        return new IntegerStatistics(cellCount, coefficients.ToArray());
    }

    /// <summary>Converts weights that are fractions to whole numbers without rounding.</summary>
    /// <param name="cellCount">The number of cells in the full table.</param>
    /// <param name="numerators">One numerator for each cell in table order, for one statistic after another.</param>
    /// <param name="denominators">One positive denominator for each numerator.</param>
    /// <remarks>
    /// This multiplies each statistic by the smallest number that makes all its weights whole, and
    /// <see cref="Multipliers"/> returns that number. It is positive, so it changes neither the order of the tables nor
    /// which of them tie.
    /// </remarks>
    /// <exception cref="ArgumentException">A length is wrong, or a denominator is not positive.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of cells is not positive.</exception>
    /// <exception cref="OverflowException">A whole-number weight does not fit in Int64.</exception>
    public static IntegerStatistics FromRatios(int cellCount, ReadOnlySpan<long> numerators, ReadOnlySpan<long> denominators)
    {
        CheckShape(cellCount, numerators.Length, nameof(numerators));
        if (denominators.Length != numerators.Length)
            throw new ArgumentException("Expected one denominator for each numerator.", nameof(denominators));

        var coefficients = new long[numerators.Length];
        var multipliers = new long[numerators.Length / cellCount];
        for (var i = 0; i < multipliers.Length; i++)
        {
            var multiplier = BigInteger.One;
            for (var cell = i * cellCount; cell < (i + 1) * cellCount; cell++)
            {
                if (denominators[cell] <= 0)
                    throw new ArgumentException($"Expected a positive denominator at position {cell}.", nameof(denominators));
                var reduced = denominators[cell] / BigInteger.GreatestCommonDivisor(numerators[cell], denominators[cell]);
                multiplier *= reduced / BigInteger.GreatestCommonDivisor(multiplier, reduced);
            }

            multipliers[i] = checked((long)multiplier);
            for (var cell = i * cellCount; cell < (i + 1) * cellCount; cell++)
                coefficients[cell] = checked((long)(numerators[cell] * multiplier / denominators[cell]));
        }

        return new IntegerStatistics(cellCount, coefficients, multipliers);
    }

    /// <summary>Makes one statistic for each total of a margin.</summary>
    /// <param name="table">The full table.</param>
    /// <param name="axes">At least one axis of the table. The last one varies fastest in the order of the statistics.</param>
    /// <exception cref="ArgumentException">There is no axis, or an axis is repeated or not from this table.</exception>
    public static IntegerStatistics FromMargin(CountTable table, params TableAxis[] axes)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(axes);
        if (axes.Length == 0)
            throw new ArgumentException("Expected at least one axis.", nameof(axes));

        // Margin checks each axis against the table.
        var totals = table.Margin(axes).Length;
        var positions = Array.ConvertAll(axes, axis => table.Axes.Index().First(pair => pair.Item.Name == axis.Name).Index);
        var cells = table.Counts.Length;
        var coefficients = new long[checked(totals * cells)];
        for (var cell = 0; cell < cells; cell++)
        {
            var levels = table.GetCoordinates(cell);
            var total = positions.Aggregate(0, (index, axis) => (index * table.Axes[axis].LevelCount) + levels[axis]);
            coefficients[(total * cells) + cell] = 1;
        }

        return new IntegerStatistics(cells, coefficients);
    }

    /// <summary>Gets the weights of one statistic, in table order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no such statistic.</exception>
    public ReadOnlySpan<long> Coefficients(int statistic)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(statistic);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(statistic, Count);
        return _coefficients.AsSpan(statistic * CellCount, CellCount);
    }

    /// <summary>Gets the weights other than zero of some of the cells, with one target for each statistic.</summary>
    internal FeasibilityProblem Select(ReadOnlySpan<int> cells, ReadOnlySpan<long> counts)
    {
        var columns = new (int, long)[cells.Length][];
        var targets = new long[Count];
        var column = new List<(int, long)>(Count);
        for (var i = 0; i < columns.Length; i++)
        {
            column.Clear();
            for (var row = 0; row < Count; row++)
            {
                var weight = _coefficients[(row * CellCount) + cells[i]];
                if (weight == 0)
                    continue;
                column.Add((row, weight));
                targets[row] = checked(targets[row] + (weight * counts[cells[i]]));
            }

            columns[i] = [.. column];
        }

        return new FeasibilityProblem(columns, targets);
    }

    private static void CheckShape(int cellCount, int length, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellCount);
        if (length == 0 || length % cellCount != 0)
            throw new ArgumentException($"Expected {cellCount} weights for each statistic, one for each cell.", parameter);
    }
}
