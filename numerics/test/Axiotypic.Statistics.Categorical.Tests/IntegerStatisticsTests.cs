// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Categorical.Tests.TableReference;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class IntegerStatisticsTests
{
    [Fact]
    public void AMarginGivesOneIndicatorForEachTotal()
    {
        var table = CountTable.Create(Axes(2, 3, 2), [4, 1, 0, 2, 3, 1, 1, 2, 2, 0, 1, 5]);
        // The order of the axes sets the order of the totals, as it does for the table itself.
        foreach (var axes in new TableAxis[][] { [table.Axes[1]], [table.Axes[0], table.Axes[2]], [table.Axes[2], table.Axes[0]] })
        {
            var statistics = IntegerStatistics.FromMargin(table, axes);
            var totals = table.Margin(axes);
            Assert.Equal((totals.Length, 12), (statistics.Count, statistics.CellCount));
            for (var i = 0; i < totals.Length; i++)
            {
                var weights = statistics.Coefficients(i).ToArray();
                Assert.All(weights, weight => Assert.InRange(weight, 0, 1));
                Assert.Equal(totals[i], weights.Zip(table.Counts.ToArray(), (weight, count) => weight * count).Sum());
                Assert.Equal(12 / totals.Length, weights.Sum());
                Assert.Equal(1, statistics.Multipliers[i]);
            }
        }
    }

    [Fact]
    public void AReorderedMarginNeedsLittleStorageBeyondItsWeights()
    {
        const int Cells = 2 * 1024 * 3;
        var table = CountTable.Create(Axes(2, 1, 1024, 3), new long[Cells]);
        TableAxis[] axes = [table.Axes[3], table.Axes[1], table.Axes[0]];
        var statistics = IntegerStatistics.FromMargin(table, axes);
        // The call allocates before it makes the weights, so a background collection can add about 8 KB to a single count.
        var allocated = AllocationCounter.Allocated(() => IntegerStatistics.FromMargin(table, axes));

        // D varies fastest in the table, A in the margin. B has only one level.
        Assert.Equal(6, statistics.Count);
        for (var total = 0; total < 6; total++)
        {
            var weights = statistics.Coefficients(total);
            for (var cell = 0; cell < Cells; cell++)
            {
                var index = (cell % 3) * 2 + cell / (1024 * 3);
                Assert.Equal(total == index ? 1L : 0L, weights[cell]);
            }
        }

        const int Bytes = 6 * Cells * sizeof(long);
        Assert.InRange(allocated, Bytes, Bytes + 8_192);
    }

    [Fact]
    public void FractionsBecomeTheSmallestWholeNumbers()
    {
        // The second row is 1/2, -1/3 and 0. The first needs no change, and the last has a common factor of its own.
        var statistics = IntegerStatistics.FromRatios(3, [2, -1, 0, 1, -2, 0, 5, 10, 15], [1, 1, 7, 2, 6, 9, 10, 10, 10]);
        Assert.Equal([1, 6, 2], statistics.Multipliers.ToArray());
        Assert.Equal([2, -1, 0], statistics.Coefficients(0).ToArray());
        Assert.Equal([3, -2, 0], statistics.Coefficients(1).ToArray());
        Assert.Equal([1, 2, 3], statistics.Coefficients(2).ToArray());
    }

    [Fact]
    public void TheWeightsAreCopied()
    {
        long[] weights = [1, 2];
        var statistics = IntegerStatistics.Create(2, weights);
        weights[0] = 9;
        Assert.Equal([1, 2], statistics.Coefficients(0).ToArray());
    }

    [Fact]
    public void AWeightThatDoesNotFitThrows()
    {
        const long large = 4_000_000_007;
        Assert.Throws<OverflowException>(() => IntegerStatistics.FromRatios(2, [1, 1], [large, large + 2]));
        // The multiplier fits here, but not the weight.
        Assert.Throws<OverflowException>(() => IntegerStatistics.FromRatios(2, [long.MaxValue, 1], [1, 2]));
        Assert.Equal([1, 1], IntegerStatistics.FromRatios(2, [1, 1], [large, large]).Coefficients(0).ToArray());
    }

    [Fact]
    public void InvalidArgumentsThrow()
    {
        var table = CountTable.Create(Axes(2, 2), [1, 2, 3, 4]);
        Assert.Throws<ArgumentOutOfRangeException>("cellCount", () => IntegerStatistics.Create(0, [1]));
        Assert.Throws<ArgumentException>("coefficients", () => IntegerStatistics.Create(2, []));
        Assert.Throws<ArgumentException>("coefficients", () => IntegerStatistics.Create(2, [1, 2, 3]));
        Assert.Throws<ArgumentException>("numerators", () => IntegerStatistics.FromRatios(2, [1], [1]));
        Assert.Throws<ArgumentException>("denominators", () => IntegerStatistics.FromRatios(2, [1, 2], [1]));
        Assert.Throws<ArgumentException>("denominators", () => IntegerStatistics.FromRatios(2, [1, 2], [1, 0]));
        Assert.Throws<ArgumentException>("denominators", () => IntegerStatistics.FromRatios(2, [1, 2], [-1, 1]));
        Assert.Throws<ArgumentNullException>("table", () => IntegerStatistics.FromMargin(null!, table.Axes[0]));
        Assert.Throws<ArgumentNullException>("axes", () => IntegerStatistics.FromMargin(table, null!));
        Assert.Throws<ArgumentException>("axes", () => IntegerStatistics.FromMargin(table));
        Assert.Throws<ArgumentException>("axes", () => IntegerStatistics.FromMargin(table, table.Axes[0], table.Axes[0]));
        Assert.Throws<ArgumentException>("axes", () => IntegerStatistics.FromMargin(table, Axes(2, 2, 2)[2]));
        var statistics = IntegerStatistics.FromMargin(table, table.Axes[0]);
        Assert.Throws<ArgumentOutOfRangeException>("statistic", () => statistics.Coefficients(2).Length);
        Assert.Throws<ArgumentOutOfRangeException>("statistic", () => statistics.Coefficients(-1).Length);
    }
}
