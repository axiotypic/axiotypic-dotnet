// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

public sealed class MatchedTableTests
{
    private const double Tolerance = 1e-10;

    [Fact]
    public void C06_PairedResponses_UseDiscordancesAndTheNullCovariance()
    {
        // Combine the last two levels to get 28 and 20 discordances in 205 pairs.
        var binary = TwoWayTable.Analyze([60, 28, 20, 97], 2, 2);
        var test = PairedTable.McNemar(binary, continuityCorrection: false);
        Assert.Equal(64.0 / 48, test.Statistic, Tolerance);
        Assert.Equal(49.0 / 48, PairedTable.McNemar(binary, continuityCorrection: true).Statistic, Tolerance);
        Assert.Equal(test, PairedTable.Symmetry(binary));
        Assert.Equal(test.Statistic, PairedTable.MarginalHomogeneity(binary).Statistic, Tolerance);

        var table = TwoWayTable.Analyze([60, 18, 10, 12, 35, 6, 8, 4, 52], 3, 3);
        Assert.Equal(205, table.Total);
        var symmetry = PairedTable.Symmetry(table);
        Assert.Equal(3, symmetry.DegreesOfFreedom);
        Assert.Equal((36.0 / 30) + (4.0 / 18) + (4.0 / 10), symmetry.Statistic, Tolerance);

        // The first two marginal differences are (8, -4). The null covariance has diagonal
        // (48, 40) and off-diagonal -30. The determinant is 1020.
        var marginal = PairedTable.MarginalHomogeneity(table);
        Assert.Equal(2, marginal.DegreesOfFreedom);
        Assert.Equal(1408.0 / 1020, marginal.Statistic, Tolerance);
        Assert.Equal(Math.Exp(-704.0 / 1020), marginal.PValue, Tolerance);
    }

    [Fact]
    public void C06_SymmetryImpliesEqualMarginsButTheConverseFails()
    {
        var symmetric = TwoWayTable.Analyze([2, 4, 1, 4, 5, 2, 1, 2, 6], 3, 3);
        Assert.Equal(0, PairedTable.Symmetry(symmetric).Statistic);
        Assert.Equal(0, PairedTable.MarginalHomogeneity(symmetric).Statistic);
        var cycle = TwoWayTable.Analyze([0, 7, 1, 1, 0, 7, 7, 1, 0], 3, 3);
        Assert.Equal(0, PairedTable.MarginalHomogeneity(cycle).Statistic);
        Assert.Equal(13.5, PairedTable.Symmetry(cycle).Statistic);
    }

    [Fact]
    public void C06_NoDiscordanceAndDisconnectedCategories_DoNotGiveSpuriousTests()
    {
        var diagonal = TwoWayTable.Analyze([3, 0, 0, 8], 2, 2);
        Assert.True(double.IsNaN(PairedTable.McNemar(diagonal, continuityCorrection: false).PValue));
        Assert.True(double.IsNaN(PairedTable.Symmetry(diagonal).Statistic));
        var disconnected = TwoWayTable.Analyze([2, 3, 0, 1, 4, 0, 0, 0, 7], 3, 3);
        Assert.True(double.IsNaN(PairedTable.MarginalHomogeneity(disconnected).PValue));
        Assert.Equal(1, PairedTable.Symmetry(disconnected).DegreesOfFreedom);
        Assert.Throws<ArgumentException>(() => PairedTable.McNemar(disconnected, continuityCorrection: true));
        var rectangle = TwoWayTable.Analyze([2, 1, 1, 3, 3, 2], 2, 3);
        Assert.Throws<ArgumentException>(() => PairedTable.Symmetry(rectangle));
        Assert.Throws<ArgumentException>(() => PairedTable.MarginalHomogeneity(rectangle));
    }

    [Fact]
    public void C08_Reversal_UsesTheFixedMarginVarianceInEachStratum()
    {
        // Within strata 3/4 > 10/15 and 2/6 > 1/4. After pooling 5/10 < 11/19.
        TwoWayTable[] strata =
        [
            TwoWayTable.Analyze([3, 1, 10, 5], 2, 2),
            TwoWayTable.Analyze([2, 4, 1, 3], 2, 2),
        ];
        Assert.All(strata, table => Assert.True(table.CompareProportions(pooled: true).Difference > 0));
        var collapsed = TwoWayTable.Analyze([5, 5, 11, 8], 2, 2);
        Assert.True(collapsed.CompareProportions(pooled: true).Difference < 0);

        // Count all allocations of four people out of 13 successes and six failures,
        // then six out of three successes and seven failures.
        var (firstMean, firstVariance) = Moments([15, 260, 1170, 1716, 715]);
        var (secondMean, secondVariance) = Moments([7, 63, 105, 35]);
        var difference = 5 - firstMean - secondMean;
        var variance = firstVariance + secondVariance;
        var result = StratifiedTable.MantelHaenszel(strata, continuityCorrection: false);
        Assert.Equal(((15.0 / 19) + 0.6) / ((10.0 / 19) + 0.4), result.OddsRatio, Tolerance);
        Assert.Equal(difference, result.Difference, Tolerance);
        Assert.Equal(variance, result.Variance, Tolerance);
        Assert.Equal(1, result.Test.DegreesOfFreedom);
        Assert.Equal(difference * difference / variance, result.Test.Statistic, Tolerance);
        Assert.Equal(result.Test.Statistic, StratifiedTable.GeneralAssociation(strata).Statistic, Tolerance);
        var corrected = StratifiedTable.MantelHaenszel(strata, continuityCorrection: true);
        Assert.InRange(difference, 0, 0.5);
        Assert.Equal(0, corrected.Test.Statistic);

        // Each diagonal stratum contributes one to the difference and 1/3 to its variance.
        var diagonal = TwoWayTable.Analyze([2, 0, 0, 2], 2, 2);
        var separated = StratifiedTable.MantelHaenszel([diagonal, diagonal], continuityCorrection: true);
        Assert.Equal(double.PositiveInfinity, separated.OddsRatio);
        Assert.Equal(1.5 * 1.5 * 3 / 2, separated.Test.Statistic, Tolerance);

        static (double Mean, double Variance) Moments(int[] frequencies)
        {
            var total = (double)frequencies.Sum();
            var mean = frequencies.Select((count, i) => i * count).Sum() / total;
            return (mean, frequencies.Select((count, i) => Math.Pow(i - mean, 2) * count).Sum() / total);
        }
    }

    [Fact]
    public void C08_GeneralAssociation_AgreesWithAllThirtySixAllocations()
    {
        TwoWayTable[] strata =
        [
            TwoWayTable.Analyze([2, 0, 0, 0, 1, 1], 2, 3),
            TwoWayTable.Analyze([1, 1, 0, 0, 1, 1], 2, 3),
        ];
        // Enumerate the six first-row selections of two labeled people from four in each stratum.
        var allocations = (from first in Pairs([0, 0, 1, 2])
                           from second in Pairs([0, 1, 1, 2])
                           select (X: first.X + second.X, Y: first.Y + second.Y)).ToArray();
        Assert.Equal(36, allocations.Length);
        var x = allocations.Average(pair => pair.X);
        var y = allocations.Average(pair => pair.Y);
        var xx = allocations.Average(pair => Math.Pow(pair.X - x, 2));
        var yy = allocations.Average(pair => Math.Pow(pair.Y - y, 2));
        var xy = allocations.Average(pair => (pair.X - x) * (pair.Y - y));
        var numerator = (yy * Math.Pow(3 - x, 2)) + (xx * Math.Pow(1 - y, 2)) - (2 * xy * (3 - x) * (1 - y));
        var expected = numerator / ((xx * yy) - (xy * xy));
        var result = StratifiedTable.GeneralAssociation(strata);
        Assert.Equal(2, result.DegreesOfFreedom);
        Assert.Equal(expected, result.Statistic, Tolerance);
        Assert.Equal(Math.Exp(-expected / 2), result.PValue, Tolerance);

        static IEnumerable<(int X, int Y)> Pairs(int[] labels)
        {
            for (var i = 0; i < labels.Length; i++)
            {
                for (var j = i + 1; j < labels.Length; j++)
                {
                    int[] pair = [labels[i], labels[j]];
                    yield return (pair.Count(value => value == 0), pair.Count(value => value == 1));
                }
            }
        }
    }

    [Fact]
    public void C08_EmptyMarginsAndInvalidStrata_AreExplicit()
    {
        var single = TwoWayTable.Analyze([1, 0, 0, 0], 2, 2);
        var fixedRow = TwoWayTable.Analyze([3, 5, 0, 0], 2, 2);
        var result = StratifiedTable.MantelHaenszel([single, fixedRow], continuityCorrection: true);
        Assert.Equal(0, result.Variance);
        Assert.True(double.IsNaN(result.Test.PValue));
        Assert.True(double.IsNaN(result.OddsRatio));
        Assert.True(double.IsNaN(StratifiedTable.GeneralAssociation([fixedRow]).Statistic));
        var rectangle = TwoWayTable.Analyze([2, 1, 1, 3, 3, 2], 2, 3);
        Assert.Throws<ArgumentException>(() => StratifiedTable.GeneralAssociation([]));
        Assert.Throws<ArgumentException>(() => StratifiedTable.GeneralAssociation([single, rectangle]));
        Assert.Throws<ArgumentException>(() => StratifiedTable.MantelHaenszel([rectangle], continuityCorrection: true));
        var wide = TwoWayTable.Analyze(Enumerable.Repeat(1, 2052).ToArray(), 2, 1026);
        Assert.Throws<ArgumentException>(() => StratifiedTable.GeneralAssociation([wide]));
    }
}
