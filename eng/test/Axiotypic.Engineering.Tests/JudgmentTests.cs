// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.PyMCComparison;

namespace Axiotypic.Engineering;

public sealed class JudgmentTests
{
    private static readonly double[] s_steady = [0.98, 1.01, 1.00, 0.99, 1.02, 1.00, 1.01, 0.99, 1.00];

    [Theory]
    [InlineData(1.0, "WithinLimit")]
    [InlineData(1.5, "Slower")]
    [InlineData(1.1, "Unclear")]
    [InlineData(0.5, "Faster")]
    [InlineData(0.95, "WithinLimit")]
    public void TheVerdictComparesTheWholeIntervalWithTheLimit(double change, string expected)
    {
        var judgment = Judgment.Of(s_steady.Select(r => r * change), 1.1);

        Assert.Equal(expected, judgment.Verdict.ToString());
        Assert.Equal(change, judgment.Median, 12);
    }

    [Fact]
    public void OneFreakPairOfNineDoesNotChangeTheVerdict()
    {
        double[] slower = [1.5, 1.5, 1.5, 1.5, 0.2, 1.5, 1.5, 1.5, 1.5];
        double[] same = [1, 1, 1, 1, 7, 1, 1, 1, 1];

        Assert.Equal(Verdict.Slower, Judgment.Of(slower, 1.1).Verdict);
        Assert.Equal(Verdict.WithinLimit, Judgment.Of(same, 1.1).Verdict);
    }

    // The largest number of ratios to leave out at each end with P(X <= number) <= 0.02 for X ~ Binomial(pairs, 1/2).
    // For 9 pairs, P(X <= 1) = 10/512 = 0.0195. For 12, P(X <= 2) = 79/4096 = 0.0193. The rest are from the same sums.
    [Theory]
    [InlineData(6, 0)]
    [InlineData(8, 0)]
    [InlineData(9, 1)]
    [InlineData(11, 1)]
    [InlineData(12, 2)]
    [InlineData(20, 4)]
    public void TheEndsOfTheIntervalHaveARiskOfAtMostTwoPercent(int pairs, int leftOut)
    {
        var judgment = Judgment.Of(Enumerable.Range(1, pairs).Select(i => (double)i).Reverse(), 1.1);

        Assert.Equal(1 + leftOut, judgment.Low);
        Assert.Equal(pairs - leftOut, judgment.High);
    }

    [Fact]
    public void TooFewPairsAreRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Judgment.Of(s_steady[..5], 1.1));
}
