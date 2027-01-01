// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent mpmath probabilities and derivatives, including both tails. See ReferenceValues/README.md.</summary>
public sealed class CloglogTests
{
    private static readonly Dictionary<double, Case> s_cases = ReferenceFile.Load("binary_links.json")
        .GetProperty("cloglog").EnumerateArray().ToDictionary(row => row.GetProperty("x").GetDouble(),
            row => new Case(row.GetProperty("probability").GetDouble(), row.GetProperty("density").GetDouble(),
                row.GetProperty("logarithm").GetDouble(), row.GetProperty("slope").GetDouble(), row.GetProperty("failure").GetDouble()));

    public static TheoryData<double> Points => [.. s_cases.Keys];

    [Theory]
    [MemberData(nameof(Points))]
    public void TheProbabilityAndBothLogProbabilitiesKeepTheirSlopes(double x)
    {
        var c = s_cases[x];
        Check(InverseCloglog, x, c.Probability, c.Density);
        Check(LogInverseCloglog, x, c.Logarithm, c.Slope);
        Check(t => Log(InverseCloglog(t)), x, c.Logarithm, c.Slope);
        Check(t => Log(1 - InverseCloglog(t)), x, c.Failure, c.Failure);
        Check(t => Log(Gather(1 - Gather(1 - InverseCloglog(t), [0]), [0])), x, c.Logarithm, c.Slope);
        Check(t => Log(1 - Gather(Concat(0.5, InverseCloglog(t)), [1])), x, c.Failure, c.Failure);
    }

    [Theory]
    [MemberData(nameof(Points))]
    public void CountsAndTheirComplementsUseThePredictorBeforeRounding(double x)
    {
        var c = s_cases[x];
        foreach (var (hits, misses, combinations) in new[] { (1, 0, 1), (0, 1, 1), (3, 7, 120), (0, 0, 1) })
        {
            var value = Math.Log(combinations) + hits * c.Logarithm + misses * c.Failure;
            var slope = hits * c.Slope + misses * c.Failure;
            var scale = hits * c.Slope - misses * c.Failure;
            var counts = Response.Binomial([hits], [hits + misses]);
            var opposite = Response.Binomial([misses], [hits + misses]);
            Check(t => new Binomial(InverseCloglog(t)).LogProbabilities(counts), x, value, slope, scale);
            Check(t => new Binomial(Gather(1 - InverseCloglog(t), [0])).LogProbabilities(opposite), x, value, slope, scale);
        }
    }

    [Fact]
    public void APackedComplementKeepsThePredictorForLogsAndCounts()
    {
        static Expr Packed(Expr x) => Gather(Concat(0.5, 1 - InverseCloglog(x)), [1]);

        var failure = s_cases[4].Failure;
        Check(x => Log(Packed(x)), 4, failure, failure);
        Check(x => new Binomial(Packed(x)).LogProbabilities(Response.Binomial([1], 1)), 4, failure, failure);
        Check(x => Log(Gather(Concat(0.5, Gather(1 - InverseCloglog(x), [0])), [1])), 4, failure, failure);
    }

    [Fact]
    public void SplittingFailuresAcrossRowsPreservesTheSharedPredictorsSlope()
    {
        // Each failure contributes −v/4. At the smallest positive v each row rounds to zero, but their slope is −1.
        foreach (var counts in new[] { Response.Binomial([0], 4), Response.Binomial([0, 0, 0, 0], 1) })
        {
            Check(v => new Binomial(InverseCloglog(Log(v) - Math.Log(4))).LogProbabilities(counts),
                double.Epsilon, -double.Epsilon, -1);
        }
    }

    [Fact]
    public void OverflowingWeightedCountsKeepTheirSlopesAcrossRows()
    {
        const double Weight = 1e308;
        var failure = -2 * (Weight * Math.Exp(-5));
        foreach (var counts in new[] { Response.Binomial([0], 2), Response.Binomial([0, 0], 1) })
        {
            Check(x => Weight * new Binomial(InverseCloglog(x)).LogProbabilities(counts), -5, failure, failure);
        }

        foreach (var counts in new[] { Response.Binomial([2], 2), Response.Binomial([1, 1], 1) })
        {
            Check(x => Weight * new Binomial(InverseCloglog(x)).LogProbabilities(counts),
                4, 2 * (Weight * s_cases[4].Logarithm), 2 * (Weight * s_cases[4].Slope));
        }
    }

    [Fact]
    public void ASmallBetaShapeCanHaveAnOverflowingDerivativeTimesConcentration()
    {
        var counts = Response.Binomial([0], 1);
        Check(x => BetaBinomial.FromMeanAndConcentration(InverseCloglog(x), 10).LogProbabilities(counts),
            Math.Log(710), -710, -710);
    }

    [Fact]
    public void AWeightCanRestoreATinyDerivative()
    {
        // At −1000 the slope and exp(x) agree to far more than double precision.
        const double Expected = 5.075958897549457e-135;
        Check(x => 1e300 * InverseCloglog(x), -1000, 0, Expected);
        Check(x => 1e300 * Log(1 - InverseCloglog(x)), -1000, 0, -Expected);
        Check(x => 1e300 * new Binomial(InverseCloglog(x)).LogProbabilities(Response.Binomial([0], 1)),
            -1000, 0, -Expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void TheCountTimesTheWeightCanOverflowWhenTheSlopeIsFinite(int hits)
    {
        // The negative log probability is 10 exp(−710) to double precision in either tail.
        // Its reciprocal fits, but ten times that reciprocal overflows.
        var counts = Response.Binomial([hits], 10);
        Check(x => Log(-new Binomial(InverseCloglog(x)).LogProbabilities(counts)),
            hits == 0 ? -710 : Math.Log(710), Math.Log(10) - 710, hits == 0 ? 1 : -710);
    }

    [Fact]
    public void ACountCanOverflowTheWeightAtAModerateRate()
    {
        const double Weight = 2e307;
        var counts = Response.Binomial([10], 10);
        Check(x => Weight * new Binomial(InverseCloglog(x)).LogProbabilities(counts), Math.Log(4),
            Weight * (10 * Math.Log(1 - Math.Exp(-4))), Weight * (40 / (Math.Exp(4) - 1)));
    }

    [Theory]
    [InlineData(6, 210, 6e307)]
    [InlineData(6, 210, -5e307)]
    [InlineData(7, 120, 5e307)]
    public void MixedCountsKeepAFiniteSlopeWhenOneOrBothWeightedTermsOverflow(int hits, int combinations, double weight)
    {
        // At x = 0 the rate is one. Each hit contributes 1 / (e − 1) to the slope and each miss contributes −1.
        var misses = 10 - hits;
        var counts = Response.Binomial([hits], 10);
        var value = Math.Log(combinations) + hits * Math.Log(1 - Math.Exp(-1)) - misses;
        var slope = hits / (Math.E - 1) - misses;
        Check(x => weight * new Binomial(InverseCloglog(x)).LogProbabilities(counts), 0, weight * value, weight * slope);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void ConcentrationCanRestoreEitherBetaShapeWhenTheProbabilityRoundsToZero(int hits)
    {
        var model = new Model();
        var mean = InverseCloglog(model.FreeParameter("x"));
        var size = model.FreeParameter("size");
        model.Observe("hit", BetaBinomial.FromMeanAndConcentration(mean, size), Response.Binomial([hits], 1));
        // One trial has the link probability regardless of concentration. Only the predictor has a nonzero slope.
        var x = hits == 1 ? -800 : Math.Log(800);
        var gradient = new double[2];
        var target = model.Compile();
        Assert.Equal(-800, target.Evaluate([x, 1e100], gradient), 1e-10);
        Assert.Equal(hits == 1 ? 1 : -800, gradient[0], 1e-10);
        Assert.InRange(Math.Abs(gradient[1]), 0, 1e-112);
        Assert.Equal(double.NegativeInfinity, target.Evaluate([x, 1], gradient));
    }

    [Fact]
    public void AnOverflowingRateOnlyPreventsAFiniteLogProbabilityWhenThereAreFailures()
    {
        Check(InverseCloglog, 1000, 1, 0);
        Check(LogInverseCloglog, 1000, 0, 0);
        Check(x => new Binomial(InverseCloglog(x)).LogProbabilities(Response.Binomial([2], 2)), 1000, 0, 0);
        var model = new Model();
        var p = InverseCloglog(model.FreeParameter("x"));
        model.Observe("hits", new Binomial(p), Response.Binomial([1], 2));
        Assert.Equal([double.NegativeInfinity, double.NaN], Density.Evaluate(model, 1000));
        Assert.Throws<ArgumentNullException>("value", () => InverseCloglog(null!));
        Assert.Throws<ArgumentNullException>("value", () => LogInverseCloglog(null!));
    }

    [Fact]
    public void PredictionsAndBetaShapesUseTheSmallTailDirectly()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        model.Outcome("miss", new Binomial(1 - Gather(InverseCloglog(4), [0, 0])), [1, 2]);
        var means = model.PredictExpectedResponse(model.SamplePrior(1, 1, token), token);
        const double Tail = 1.9423376049564018e-24;
        Assert.Equal(Tail, means["miss"].Draws(0)[0], 1e-37);
        Assert.Equal(2 * Tail, means["miss"].Draws(1)[0], 2e-37);
        Check(x => BetaShapes.FromMeanAndConcentration(InverseCloglog(x), 2)[1], 4, 2 * Tail, -2 * s_cases[4].Density);
        Check(x => BetaShapes.FromMeanAndConcentration(Gather(1 - InverseCloglog(x), [0]), 2)[0],
            4, 2 * Tail, -2 * s_cases[4].Density);
    }

    private static void Check(Func<Expr, Expr> function, double x, double value, double slope, double? scale = null)
    {
        var model = new Model();
        model.AddLogDensity(Sum(function(model.FreeParameter("x"))));
        var actual = Density.Evaluate(model, x);
        Assert.Equal(value, actual[0], Allowed(Math.Abs(value)));
        Assert.Equal(slope, actual[1], Allowed(scale ?? Math.Abs(slope)));

        // A rounding error in exp(x) enters the next exponential in absolute units, up to about 750 times larger.
        static double Allowed(double magnitude) => magnitude == 0 ? 0 : Math.Max(double.Epsilon, 2e-13 * magnitude);
    }

    private sealed record Case(double Probability, double Density, double Logarithm, double Slope, double Failure);
}
