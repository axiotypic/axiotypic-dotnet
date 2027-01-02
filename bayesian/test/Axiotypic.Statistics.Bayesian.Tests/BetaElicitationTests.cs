// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Compares fitted shapes with 50-digit solutions. <c>ReferenceValues/README.md</c> gives the tolerances.
/// </summary>
public sealed class BetaElicitationTests
{
    private const double PairTolerance = 1e-10;
    private const double TripleTolerance = 1e-6;
    private static readonly JsonElement s_data = ReferenceFile.Load("probability_priors.json");

    public static TheoryData<string> Pairs => ReferenceFile.Names(s_data.GetProperty("pairs"));
    public static TheoryData<string> Triples => ReferenceFile.Names(s_data.GetProperty("triples"));

    [Theory]
    [MemberData(nameof(Pairs))]
    public void TwoQuantilesFixBothShapes(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("pairs"), name);
        var stated = Stated(test);
        var fit = BetaElicitation.FromQuantiles(stated[0], stated[1]);
        CheckShapes(test, fit, PairTolerance);
        Assert.Equal(2, fit.Quantiles.Count);
        for (var i = 0; i < 2; i++)
        {
            var quantile = fit.Quantiles[i];
            Assert.Equal(stated[i], (quantile.Level, quantile.Value));
            Assert.Equal(quantile.Level, quantile.FittedLevel, 1e-12);
            Assert.Equal(quantile.Value, quantile.FittedValue, 1e-12);
        }

        Assert.InRange(fit.GetLoss(BetaElicitationLoss.Levels), 0, 1e-23);
        Assert.InRange(fit.GetLoss(BetaElicitationLoss.Values), 0, 1e-23);
    }

    [Theory]
    [MemberData(nameof(Triples))]
    public void ThreeQuantilesGiveTheSmallestLoss(string name)
    {
        var test = ReferenceFile.Find(s_data.GetProperty("triples"), name);
        var stated = Stated(test);
        var (loss, other) = test.GetProperty("loss").GetString() == "levels"
            ? (BetaElicitationLoss.Levels, BetaElicitationLoss.Values)
            : (BetaElicitationLoss.Values, BetaElicitationLoss.Levels);
        var fit = BetaElicitation.FromQuantiles(stated[0], stated[1], stated[2], loss);
        CheckShapes(test, fit, TripleTolerance);
        var smallest = test.GetProperty("smallest").GetDouble();
        Assert.Equal(smallest, fit.GetLoss(loss), (1e-9 * smallest) + 1e-18);

        // Each choice of loss must win on its own terms, so a mix-up of the two would fail here.
        var rival = BetaElicitation.FromQuantiles(stated[0], stated[1], stated[2], other);
        Assert.True(fit.GetLoss(loss) < rival.GetLoss(loss));
        Assert.True(rival.GetLoss(other) < fit.GetLoss(other));
    }

    [Theory]
    [InlineData(BetaElicitationLoss.Levels)]
    [InlineData(BetaElicitationLoss.Values)]
    public void ThreeQuantilesOfABetaGiveItBack(BetaElicitationLoss loss)
    {
        foreach (var (alpha, beta) in new[] { (2.0, 6.0), (0.5, 0.75), (300.0, 20.0), (2e6, 3e6) })
        {
            var source = new BetaDistribution(alpha, beta);
            var fit = BetaElicitation.FromQuantiles((0.1, source.Quantile(0.1)), (0.4, source.Quantile(0.4)),
                (0.95, source.Quantile(0.95)), loss);
            Assert.Equal(alpha, fit.Distribution.Alpha, TripleTolerance * alpha);
            Assert.Equal(beta, fit.Distribution.Beta, TripleTolerance * beta);
            Assert.InRange(fit.GetLoss(loss), 0, 1e-18);
        }
    }

    [Fact]
    public void ACentralIntervalAndItsTwoEndsGiveTheSameShapes()
    {
        var expected = BetaDistribution.FromInterval(0.05, 0.4, 0.9);
        var actual = BetaElicitation.FromQuantiles((0.05, 0.05), (0.95, 0.4)).Distribution;
        Assert.Equal(expected.Alpha, actual.Alpha, PairTolerance * expected.Alpha);
        Assert.Equal(expected.Beta, actual.Beta, PairTolerance * expected.Beta);
    }

    [Fact]
    public void TheOppositeOutcomeSwapsTheShapes()
    {
        var success = BetaElicitation.FromQuantiles((0.25, 0.125), (0.5, 0.25), (0.75, 0.5), BetaElicitationLoss.Values);
        var failure = BetaElicitation.FromQuantiles((0.25, 0.5), (0.5, 0.75), (0.75, 0.875), BetaElicitationLoss.Values);
        Assert.Equal(success.Distribution.Alpha, failure.Distribution.Beta, TripleTolerance * success.Distribution.Alpha);
        Assert.Equal(success.Distribution.Beta, failure.Distribution.Alpha, TripleTolerance * success.Distribution.Beta);
    }

    [Theory]
    [InlineData(0, 0.3, 0.9, 0.6, "first")]
    [InlineData(1, 0.3, 0.9, 0.6, "first")]
    [InlineData(double.NaN, 0.3, 0.9, 0.6, "first")]
    [InlineData(0.5, 0, 0.9, 0.6, "first")]
    [InlineData(0.5, double.NaN, 0.9, 0.6, "first")]
    [InlineData(0.5, 0.3, 0.9, 1, "second")]
    [InlineData(0.5, 0.3, 0.5, 0.6, "second")]
    [InlineData(0.5, 0.3, 0.9, 0.3, "second")]
    [InlineData(0.9, 0.6, 0.5, 0.3, "second")]
    // The shapes would be about 4e23.
    [InlineData(0.5, 0.5, 0.9, 0.500000000001, "second")]
    // Even two shapes of 0.005 leave too much between these values.
    [InlineData(0.1, 1e-300, 0.9, 0.9999999999999999, "second")]
    public void APairThatNoBetaCanHaveIsRefused(double level, double value, double nextLevel, double nextValue, string name)
    {
        Assert.Throws<ArgumentOutOfRangeException>(name,
            () => BetaElicitation.FromQuantiles((level, value), (nextLevel, nextValue)));
    }

    [Fact]
    public void ThreeQuantilesMustIncreaseAndHaveAKnownLoss()
    {
        Assert.Throws<ArgumentOutOfRangeException>("third",
            () => BetaElicitation.FromQuantiles((0.1, 0.2), (0.5, 0.3), (0.4, 0.4), BetaElicitationLoss.Levels));
        Assert.Throws<ArgumentOutOfRangeException>("loss",
            () => BetaElicitation.FromQuantiles((0.1, 0.2), (0.5, 0.3), (0.9, 0.4), (BetaElicitationLoss)2));
        var fit = BetaElicitation.FromQuantiles((0.1, 0.2), (0.9, 0.4));
        Assert.Throws<ArgumentOutOfRangeException>("loss", () => fit.GetLoss((BetaElicitationLoss)(-1)));

        // The best shapes would be far above the largest one allowed.
        Assert.Throws<ArithmeticException>(() => BetaElicitation.FromQuantiles((0.1, 0.5), (0.5, 0.500000000001),
            (0.9, 0.500000000002), BetaElicitationLoss.Levels));
    }

    [Fact]
    public void TheTextShowsStatedAndFittedValues()
    {
        // Beta(2, 1) has the quantile √p at level p, so these are exact.
        var fit = BetaElicitation.FromQuantiles((0.25, 0.5), (0.81, 0.9));
        Assert.Equal("Beta(2, 1): 0.5 for 0.5 at level 0.25, 0.9 for 0.9 at level 0.81", fit.ToString());
    }

    [Theory]
    [InlineData(1e-300, "1E-300")]
    [InlineData(0.00001, "1E-05")]
    [InlineData(0.025, "0.025")]
    [InlineData(0.05, "0.05")]
    [InlineData(1 / 3.0, "0.3333")]
    [InlineData(0.5, "0.5")]
    [InlineData(0.95, "0.95")]
    [InlineData(0.975, "0.975")]
    [InlineData(0.9999, "0.9999")]
    [InlineData(0.99994, "0.9999")]
    [InlineData(0.99996, "0.99996")]
    [InlineData(0.99999, "0.99999")]
    [InlineData(0.999996, "0.999996")]
    [InlineData(0.99999949, "0.999999")]
    [InlineData(0.9999999999999999, "0.9999999999999999")]
    public void TheTextNeverRoundsALevelToZeroOrOne(double level, string expected)
    {
        var (fit, levels) = level < 0.5
            ? (BetaElicitation.FromQuantiles((level, 0.3), (0.6, 0.9)), new[] { expected, "0.6" })
            : (BetaElicitation.FromQuantiles((0.4, 0.3), (level, 0.9)), ["0.4", expected]);
        Assert.Equal(levels, fit.ToString().Split(" at level ").Skip(1).Select(part => part.Split(',')[0]));
    }

    [Theory]
    [InlineData(0.00001, "1E-05")]
    [InlineData(0.9, "0.9")]
    [InlineData(0.99994, "0.9999")]
    [InlineData(0.99996, "0.99996")]
    [InlineData(0.99999, "0.99999")]
    [InlineData(0.99999949, "0.999999")]
    public void TheTextNeverRoundsAValueToZeroOrOne(double value, string expected)
    {
        // Two quantiles are matched, so the fitted value reads like the stated one.
        var fit = value < 0.5
            ? BetaElicitation.FromQuantiles((0.25, value), (0.75, 0.5))
            : BetaElicitation.FromQuantiles((0.25, 0.5), (0.75, value));
        Assert.Contains($" {expected} for {expected} at level {(value < 0.5 ? "0.25" : "0.75")}", fit.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheTextShowsTheLargestStatedValueBelowOne()
    {
        var fit = BetaElicitation.FromQuantiles((0.25, 0.5), (0.75, double.BitDecrement(1)));
        Assert.EndsWith(" for 0.9999999999999999 at level 0.75", fit.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AFittedValueThatIsOneReadsAsOne()
    {
        // The fitted value at 0.95 is about 1e-30 below 1, which is far closer than any double other than 1.
        var fit = BetaElicitation.FromQuantiles((0.1, 0.01), (0.2, 0.5), (0.95, 0.9999), BetaElicitationLoss.Values);
        Assert.Equal(1, fit.Quantiles[2].FittedValue);
        Assert.EndsWith(" 1 for 0.9999 at level 0.95", fit.ToString(), StringComparison.Ordinal);
    }

    private static (double Level, double Value)[] Stated(JsonElement test) =>
        [.. test.GetProperty("stated").EnumerateArray().Select(pair => (pair[0].GetDouble(), pair[1].GetDouble()))];

    private static void CheckShapes(JsonElement test, BetaElicitation fit, double tolerance)
    {
        var shapes = ReferenceFile.Doubles(test.GetProperty("shapes"));
        Assert.Equal(shapes[0], fit.Distribution.Alpha, tolerance * shapes[0]);
        Assert.Equal(shapes[1], fit.Distribution.Beta, tolerance * shapes[1]);
    }
}
