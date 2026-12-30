// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Priors for probabilities behind each link. ReferenceValues/README.md describes the reference densities. The other
/// expected values are exact.
/// </summary>
public sealed class LinkPriorTests
{
    private static readonly JsonElement s_densities = ReferenceFile.Load("flight_sensitivity.json").GetProperty("densities");
    private static readonly JsonElement s_designs = ReferenceFile.Load("probability_priors.json").GetProperty("designs");

    public static TheoryData<string> Densities => ReferenceFile.Names(s_densities);
    public static TheoryData<string> Links => ["logit", "probit", "cloglog"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Densities))]
    public void TheDensityAndItsGradientMatchANumericalChangeOfVariables(string name)
    {
        var test = ReferenceFile.Find(s_densities, name);
        var design = ReferenceFile.Find(s_designs, test.GetProperty("design").GetString()!);
        double[][] rows = [.. design.GetProperty("anchors").EnumerateArray().Select(ReferenceFile.Doubles)];
        var prior = Prior(test.GetProperty("link").GetString()!, Encode(rows),
            [.. ReferenceFile.Doubles(design.GetProperty("alpha")).Zip(ReferenceFile.Doubles(design.GetProperty("beta")))]);
        var model = new Model();
        model.Coefficients("beta", prior);
        var target = model.Compile();
        foreach (var density in test.GetProperty("densities").EnumerateArray())
        {
            var point = ReferenceFile.Doubles(density.GetProperty("point"));
            var gradient = new double[point.Length];
            var expected = density.GetProperty("value").GetDouble();
            AssertClose(expected, prior.LogDensity(point));
            AssertClose(expected, target.Evaluate(point, gradient));
            foreach (var (slope, actual) in ReferenceFile.Doubles(density.GetProperty("gradient")).Zip(gradient))
            {
                AssertClose(slope, actual);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Links))]
    public void CountsAtTheProfilesUpdateEachBetaPriorExactly(string link)
    {
        // With every observation at a profile, s successes and f failures turn Beta(a, b) into Beta(a + s, b + f). That is
        // true for any link, because the link only renames the probabilities.
        var design = Groups();
        var prior = Prior(link, design, (4, 4), (4, 1));
        var updated = Prior(link, design, (4 + 7, 4 + 5), (4 + 9, 1 + 3));
        var model = new Model();
        var beta = model.Coefficients("beta", prior);
        model.Observe("y", new Binomial(Probability(link, Functions.Dot(design, beta))), Response.Binomial([7, 9], [12, 12]));
        var target = model.Compile();

        // C(12, 7) B(11, 9) / B(4, 4) and C(12, 9) B(13, 4) / B(4, 1), with B(a, b) = (a - 1)! (b - 1)! / (a + b - 1)!.
        var evidence = 792 * (Factorial(10) * Factorial(8) / Factorial(19)) / (6 * 6 / 5040.0)
            * (220 * (Factorial(12) * 6 / Factorial(16)) / (6 / 24.0));
        var gradient = new double[2];
        foreach (var point in new double[][] { [0, 0], [0.5, -0.25], [-3, 4], [-6, 5] })
        {
            AssertClose(updated.LogDensity(point) + Math.Log(evidence), target.Evaluate(point, gradient));
            GraphTests.CheckGradient(target, point, 1e-5);
        }
    }

    [Theory]
    [MemberData(nameof(Links))]
    public void PriorDrawsGiveEachProbabilityItsBetaDistribution(string link)
    {
        var design = Groups();
        var model = new Model();
        var beta = model.Coefficients("beta", Prior(link, design, (4, 4), (1, 0.577)));
        model.Deterministic("p", Probability(link, Functions.Dot(design, beta)));
        const int Count = 40_000;
        var p = model.SamplePrior(Count, 1067, Token)["p"];
        Check(p.Draws(0), 0.5, 1 / 36.0);
        Check(p.Draws(1), 1 / 1.577, 0.577 / (1.577 * 1.577 * 2.577));

        static void Check(double[] values, double expected, double variance)
        {
            var mean = values.Average();
            Assert.Equal(expected, mean, 5 * Math.Sqrt(variance / Count));
            Assert.Equal(variance, values.Average(value => (value - expected) * (value - expected)), 0.05 * variance);
        }
    }

    [Theory]
    [MemberData(nameof(Links))]
    public void DrawsKeepAProbabilityTooSmallForADouble(string link)
    {
        // For Beta(a, 1), minus a ln(p) has an exponential distribution with mean one. A double cannot hold a probability
        // below about exp(-745). With a = 0.005 about one draw in 41 is smaller.
        const int Count = 10_000;
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 1]).Build();
        var model = new Model();
        model.Coefficients("beta", Prior(link, design, (0.005, 1), (1, 1)));
        var beta = model.SamplePrior(Count, 1067, Token)["beta"];

        // Below exp(-37) the log odds and the complementary log-log both agree with ln(p). Their positive values are rare
        // here and small.
        double[] logarithms = [.. beta.Draws(0).Zip(beta.Draws(1), (intercept, slope) => intercept - slope)
            .Select(x => link == "probit" ? NormalKernels.LogProbability(x) : Math.Min(x, 0))];
        Assert.Equal(-200, logarithms.Average(), 5 * 200 / Math.Sqrt(Count));
        Assert.InRange(logarithms.Count(value => value < -745), 150, 350);
        Assert.All(logarithms, value => Assert.True(double.IsFinite(value)));
    }

    [Theory]
    [InlineData(-1e300)]
    [InlineData(-1e6)]
    [InlineData(-700.0001)]
    [InlineData(-699.9999)]
    [InlineData(-30)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2.5)]
    [InlineData(800)]
    public void EachPredictorReturnsItsLogOdds(double logOdds)
    {
        var x = NormalKernels.QuantileAtLogOdds(logOdds);
        AssertClose(logOdds, NormalKernels.LogProbability(x) - NormalKernels.LogProbability(-x));
        var y = CloglogKernels.PredictorAtLogOdds(logOdds);
        AssertClose(logOdds, CloglogKernels.LogSuccess(y, Math.Exp(y)) + Math.Exp(y));
    }

    [Fact]
    public void SolveUsesTheQuantileOfEachLink()
    {
        var design = Groups();
        var probit = Prior("probit", design, (1, 1), (1, 1)).Solve([0.5, 0.975]);
        Assert.Equal(0, probit[0], 1e-15);
        Assert.Equal(1.959963984540054, probit[1], 1e-14);
        var cloglog = Prior("cloglog", design, (1, 1), (1, 1)).Solve([1 - Math.Exp(-1), 1 - Math.Exp(-Math.E)]);
        Assert.Equal(0, cloglog[0], 1e-15);
        Assert.Equal(1, cloglog[1], 1e-14);
    }

    [Fact]
    public void ADensityOfZeroAndAMissingPriorAreReported()
    {
        Assert.Throws<ArgumentNullException>("prior", () => InducedPrior.Probit(null!));
        Assert.Throws<ArgumentNullException>("prior", () => InducedPrior.Cloglog(null!));

        // At a predictor of 800, exp(800) overflows. The chance of a failure is exp(-exp(800)), so the density is zero.
        var prior = Prior("cloglog", Groups(), (1, 1), (1, 1));
        Assert.Equal(double.NegativeInfinity, prior.LogDensity([800, 0]));
        Assert.Throws<ArgumentOutOfRangeException>("probabilities", () => prior.Solve([0.5, 1]));
    }

    private static InducedPrior Prior(string link, DesignMatrix anchors, params (double Alpha, double Beta)[] shapes)
    {
        var chances = ProfileProbabilityPrior.Create(anchors,
            [.. shapes.Select(pair => new BetaDistribution(pair.Alpha, pair.Beta))]);
        return link switch
        {
            "logit" => InducedPrior.Logit(chances),
            "probit" => InducedPrior.Probit(chances),
            _ => InducedPrior.Cloglog(chances),
        };
    }

    private static Expr Probability(string link, Expr predictor) => link switch
    {
        "logit" => Functions.Logistic(predictor),
        "probit" => Functions.Phi(predictor),
        _ => Functions.InverseCloglog(predictor),
    };

    private static DesignMatrix Groups() =>
        new DesignMatrixBuilder().Intercept().Categorical<string>("group", ["A", "B"], ["A", "B"]).Build();

    private static DesignMatrix Encode(double[][] rows)
    {
        var builder = new DesignMatrixBuilder().Intercept();
        for (var j = 1; j < rows[0].Length; j++)
        {
            builder.Continuous<double>($"x{j}", [.. rows.Select(row => row[j])]);
        }

        return builder.Build();
    }

    private static double Factorial(int n) => Enumerable.Range(1, n).Aggregate(1.0, (product, i) => product * i);

    private static void AssertClose(double expected, double actual) =>
        Assert.Equal(expected, actual, 1e-10 + (1e-8 * Math.Abs(expected)));
}
