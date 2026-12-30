// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.PyMCComparison;

namespace Axiotypic.Engineering;

/// <summary>Checks the parts of the PyMC comparison that decide whether a version is slower.</summary>
public sealed class BenchmarkComparisonTests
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

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0)]
    public void ARatioThatIsNotAPositiveNumberIsRefused(double ratio) =>
        Assert.Throws<ArgumentException>(() => Judgment.Of([.. s_steady[1..], ratio], 1.1));

    [Fact]
    public void ASamplerThatNeverMovedIsAFailure()
    {
        var still = Score.Measure(new(Enumerable.Repeat(1.5, 4 * 500).ToArray(), 4, 500, 1));
        var random = new Random(1);
#pragma warning disable CA5394 // Any draws that vary will do.
        var moving = Score.Measure(new([.. Enumerable.Range(0, 4 * 500).Select(_ => random.NextDouble())], 4, 500, 1));
#pragma warning restore CA5394

        var error = Assert.Throws<InvalidDataException>(() => still.UsableBulk("the new version with seed 100"));
        Assert.Contains("the new version with seed 100", error.Message, StringComparison.Ordinal);
        Assert.Equal(moving.Bulk, moving.UsableBulk("any"));
    }

    [Theory]
    [InlineData("8", 8)]
    [InlineData("8.9", null)]
    [InlineData("-8", null)]
    [InlineData("many", null)]
    public void ACountIsAWholeNumber(string text, int? expected) =>
        Assert.Equal(expected, Parse("--pairs", text)!.Count("--pairs", 9));

    [Theory]
    [InlineData("1.25", 1.25)]
    [InlineData("Infinity", null)]
    [InlineData("NaN", null)]
    [InlineData("1,25", null)]
    public void ALimitIsAFiniteNumber(string text, double? expected) =>
        Assert.Equal(expected, Parse("--limit", text)!.Ratio("--limit", 1.1));

    [Fact]
    public void ArgumentsSelectPartsAndModelsInAnyOrder()
    {
        var chosen = Parse("radon", "--pairs", "12", "fits")!;

        Assert.Equal(["fits"], chosen.Parts);
        Assert.Equal(["radon"], chosen.ModelNames);
        Assert.Equal(12, chosen.Count("--pairs", 9));
        Assert.Equal(1.1, chosen.Ratio("--limit", 1.1));
        Assert.Equal(["schools", "radon"], Parse("fits")!.ModelNames);
        Assert.Null(Parse("nothing"));
        Assert.Null(Parse("--pairs"));
    }

    private static Selection? Parse(params string[] arguments) =>
        Selection.Parse(arguments, ["gradients", "fits"], ["schools", "radon"], ["--pairs", "--limit"], []);
}
