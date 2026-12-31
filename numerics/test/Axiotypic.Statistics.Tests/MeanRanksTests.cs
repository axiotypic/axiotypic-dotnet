// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

public sealed class MeanRanksTests
{
    [Fact]
    public void EqualValuesShareTheirMeanRankAndCountAsTies()
    {
        // The three fours have ranks 2, 3 and 4, and the two nines have ranks 6 and 7. The ties are 27 - 3 and 8 - 2.
        double[] values = [9, 4, 1, 4, 7, 9, 4];
        var ranks = new double[values.Length];
        Assert.True(Stats.TryGetMeanRanks<double>(values, ranks, out var ties));
        Assert.Equal([6.5, 3, 1, 3, 5, 6.5, 3], ranks);
        Assert.Equal((UInt128)30, ties);
        Assert.Equal([9, 4, 1, 4, 7, 9, 4], values);
    }

    [Fact]
    public void DifferentValuesHaveNoTies()
    {
        int[] values = [5, -2, 8];
        var ranks = new double[3];
        Assert.True(Stats.TryGetMeanRanks<int>(values, ranks, out var ties));
        Assert.Equal([2.0, 1.0, 3.0], ranks);
        Assert.Equal(UInt128.Zero, ties);
        Assert.True(Stats.TryGetMeanRanks<int>([], [], out ties));
        Assert.Equal(UInt128.Zero, ties);
    }

    [Fact]
    public void AMissingValueHasNoRank()
    {
        Assert.False(Stats.TryGetMeanRanks<double>([1, double.NaN], new double[2], out _));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(1, "0")]
    [InlineData(2, "6")]
    [InlineData(1000, "999999000")]
    [InlineData(int.MaxValue, "9903520300447984148205797376")]
    public void TheCubeIsExactForAnyLength(int n, string expected)
    {
        Assert.Equal(UInt128.Parse(expected, null), Stats.GetCubeLessItself(n));
    }
}
