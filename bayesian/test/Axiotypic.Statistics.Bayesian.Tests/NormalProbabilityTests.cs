// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Compares normal probabilities, their logarithms and the counts that use them with high-precision values.
/// <c>ReferenceValues/README.md</c> describes the values.
/// </summary>
public sealed class NormalProbabilityTests
{
    // Fixed before the first comparison, and the same as in ExpressionFunctionTests. Allow 16 roundings at the scale of
    // each result, with no absolute floor to hide a lost tail.
    private const double Tolerance = 16 * 2.220446049250313e-16;

    private static readonly JsonElement s_data = ReferenceFile.Load("normal_probability.json");
    private static readonly Dictionary<double, Case> s_cases = s_data.GetProperty("probabilities").EnumerateArray()
        .Select(entry => new Case(Number(entry, "x"), Number(entry, "probability"), Number(entry, "density"),
            Number(entry, "logarithm"), Number(entry, "slope")))
        .ToDictionary(entry => entry.X);

    public static TheoryData<double> Points => [.. s_cases.Keys];

    // The two functions, and the ways to write a probability of success that keep x.
    private static readonly Func<Expr, Expr>[] s_probabilities =
    [
        Phi,
        x => 1 - Phi(-x),
        x => Gather(Phi(Concat(0.5, x)), [1]),
        x => Gather(Phi(x), [0]),
        x => 1 - Gather(1 - Gather(Phi(x), [0]), [0]),
        // Joining several values first makes one vector of rounded probabilities.
        x => Gather(Concat(0.5, Phi(x), 0.25), [1]),
    ];

    [Theory]
    [MemberData(nameof(Points))]
    public void TheProbabilityItsLogarithmAndTheirSlopesMatch(double x)
    {
        var expected = s_cases[x];
        Check(Phi, x, expected.Probability, expected.Density);
        Check(LogPhi, x, expected.Logarithm, expected.Slope);
        foreach (var probability in s_probabilities)
        {
            Check(value => Log(probability(value)), x, expected.Logarithm, expected.Slope);
        }
    }

    [Fact]
    public void ALogarithmFarInTheTailIsNotTheLogarithmOfARoundedProbability()
    {
        // The values in issue 1431. A product hides the argument, so only the rounded probability is left.
        Check(LogPhi, -3, -6.607726221510349, 3.2830986549304364);
        Check(LogPhi, -10, -53.23128515051247, 10.098093233962512);
        Check(LogPhi, -40, -804.6084420137538, 40.02496884720726);
        Rejects(x => Log(1 * Phi(x)), -40);
        // Half of the square fits up to about 1.9e154, and the fit rejects what does not.
        Rejects(LogPhi, -2e154);
    }

    // The slope is the density of x, which adds up over the terms. The logarithm has a slope of its own for each of them.
    [Fact]
    public void AWeightCanBringATinySlopeBackIntoRange()
    {
        // mpmath 1.4.1 at 60 decimal digits, with 1e300 as the exact value of its double: 1e300 exp(-800) / √(2π).
        const double Slope = 1.4632702508383034e-48;
        Check(x => 1e300 * Phi(x), -40, 0, Slope);
        Check(x => 1e300 * Phi(x), 40, 1e300, Slope);
        Check(x => 1e300 * LogPhi(x), 40, 0, Slope);
        Check(x => 1e300 * new Binomial(Phi(x)).LogProbabilities(Response.Binomial([1], 1)), 40, 0, Slope);
        Check(x => 1e300 * new Binomial(Phi(-x)).LogProbabilities(Response.Binomial([0], 1)), 40, 0, Slope);
    }

    [Fact]
    public void AWeightThatOverflowsRejectsThePositionEvenWhereTheDensityIsZero()
    {
        // Each value is zero, so the forward pass is finite.
        Rejects(x => 1e300 * (1e300 * Phi(x)), -70);
        Rejects(x => 1e300 * (1e300 * LogPhi(x)), 70);
    }

    [Theory]
    [MemberData(nameof(Points))]
    public void CountsUseTheArgumentOfTheProbability(double x)
    {
        var (success, failure) = (s_cases[x], s_cases[-x]);
        foreach (var (hits, trials, combinations) in new[] { (1, 1, 1.0), (0, 1, 1.0), (3, 10, 120.0), (0, 0, 1.0) })
        {
            var misses = trials - hits;
            var logSuccess = hits == 0 ? 0 : hits * success.Logarithm;
            var logFailure = misses == 0 ? 0 : misses * failure.Logarithm;
            foreach (var probability in s_probabilities)
            {
                Expr Terms(Expr value) => new Binomial(probability(value)).LogProbabilities(Response.Binomial([hits], [trials]));
                if (!double.IsFinite(logSuccess + logFailure))
                {
                    Rejects(Terms, x);
                    continue;
                }

                // Both terms have one sign, but the slopes have opposite signs and can cancel.
                Check(Terms, x, Math.Log(combinations) + logSuccess + logFailure,
                    (hits * success.Slope) - (misses * failure.Slope),
                    Math.Log(combinations) - logSuccess - logFailure, (hits * success.Slope) + (misses * failure.Slope));
            }
        }
    }

    // One success in one trial, 40 standard deviations below the middle. The probability is about 1e-349.
    [Fact]
    public void ALookupByGroupKeepsTheArgumentOfEachRow()
    {
        var groups = GroupIndex.Create(Series.Create(["a", "b", "b", "a"], name: "person"), levels: ["a", "b"]);
        var counts = Response.Binomial([1, 0, 1, 1], 1);
        double[] point = [-40, 3];
        var expected = new[]
        {
            (2 * s_cases[-40].Logarithm) + s_cases[-3].Logarithm + s_cases[3].Logarithm,
            2 * s_cases[-40].Slope,
            s_cases[3].Slope - s_cases[-3].Slope,
        };
        foreach (var probability in new Func<Expr, Expr>[]
        {
            x => Phi(x[groups]), x => Phi(x)[groups], x => 1 - Phi(-x)[groups], x => (1 - Phi(-x))[groups],
        })
        {
            var model = new Model();
            var x = model.FreeParameter("x", Dimension.ForGroups(groups));
            model.Observe("hits", new Binomial(probability(x)), counts);
            var actual = Density.Evaluate(model, point);
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], actual[i], Tolerance * Math.Abs(expected[i]));
            }
        }
    }

    [Fact]
    public void LargeCountsKeepBothTailsAcrossRowBlocks()
    {
        const int Rows = 4101;
        const int Count = 1_000_000;
        var model = new Model();
        var x = model.FreeParameter("x");
        var rows = x * Expr.Constant(Enumerable.Range(0, Rows).Select(i => i % 2 == 0 ? 1.0 : -1.0).ToArray());
        var hits = Enumerable.Range(0, Rows).Select(i => i % 2 == 0 ? Count : 0).ToArray();
        model.Observe("rows", new Binomial(Phi(rows)), Response.Binomial(hits, Count));
        model.Observe("shared", new Binomial(Phi(x)), Response.Binomial([Count, Count], Count));

        // At 38.5 the tail rounds to zero, and a million of them do not. The next term of the series is negligible even
        // then. Allow one subnormal step for each row and one for the total.
        var total = (Rows + 2.0) * Count;
        var logTail = s_cases[-38.5].Logarithm + Math.Log(total);
        var tolerance = (Rows + 3) * double.Epsilon;
        var actual = Density.Evaluate(model, 38.5);
        Assert.Equal(-Math.Exp(logTail), actual[0], tolerance);
        Assert.Equal(Math.Exp(logTail) * s_cases[-38.5].Slope, actual[1], tolerance);
        Assert.True(actual[0] < -1000 * tolerance);
    }

    [Fact]
    public void EventsAndBetaShapesUseTheArgumentToo()
    {
        var far = s_cases[-40];
        Check(x => new Poisson(Phi(x)).LogProbabilities(Response.Poisson([1])), -40, far.Logarithm, far.Slope);
        Check(x => new Poisson(1 - Phi(-x)).LogProbabilities(Response.Poisson([1])), -40, far.Logarithm, far.Slope);
        // With a mean this small, one event has a log probability of the logarithm of the mean.
        Check(x => new NegativeBinomial(Phi(x), 2).LogProbabilities(Response.Poisson([1])), -40, far.Logarithm, far.Slope);

        // The probability rounds to 1 here, so a subtraction from it would give a second shape of zero.
        var (first, second) = (s_cases[10], s_cases[-10]);
        foreach (var mean in s_probabilities)
        {
            Check(x => BetaShapes.FromMeanAndConcentration(mean(x), 2)[0], 10, 2 * first.Probability, 2 * first.Density);
            Check(x => BetaShapes.FromMeanAndConcentration(mean(x), 2)[1], 10, 2 * second.Probability, -2 * second.Density);
        }
    }

    [Fact]
    public void PredictionsUseTheArgumentToo()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        var complement = 1 - Phi(10);
        model.Outcome("complement", new Binomial(complement), [1]);
        model.Outcome("rows", new Binomial(Gather(complement, [0, 0])), [1, 1]);
        model.Outcome("poisson", new Poisson(Gather(complement, [0, 0])), 2);
        model.Outcome("negativeBinomial", new NegativeBinomial(Gather(complement, [0, 0]), 2), 2);

        var means = model.PredictExpectedResponse(model.SamplePrior(1, 1, token), token);

        var expected = s_cases[-10].Probability;
        Assert.Equal(expected, means["complement"].Draws()[0], Tolerance * expected);
        Assert.Equal(expected, means["rows"].Draws(1)[0], Tolerance * expected);
        Assert.Equal(expected, means["poisson"].Draws(1)[0], Tolerance * expected);
        Assert.Equal(expected, means["negativeBinomial"].Draws(1)[0], Tolerance * expected);
    }

    [Fact]
    public void ACustomDistributionCanDivideByTheNormalProbabilityOfItsRange()
    {
        // A normal distribution that is limited to positive values. With a mean of -80 and a standard deviation of 2, the
        // probability of a positive value is below the range of a double. The value is from mpmath 1.4.1 at 60 digits,
        // and SciPy's truncnorm agrees to 2e-13.
        const double Expected = -60.14009990002166;
        foreach (var useLogarithm in new[] { true, false })
        {
            var model = new Model();
            var truncated = new CustomDistribution("Positive normal", DistributionSupport.Positive,
                [model.FreeParameter("mean"), 2], (x, p) =>
                {
                    var z = (x - p[0]) / p[1];
                    var range = p[0] / p[1];
                    return (-0.5 * z * z) - Log(p[1]) - (0.5 * Math.Log(2 * Math.PI))
                        - (useLogarithm ? LogPhi(range) : Log(Phi(range)));
                });
            model.AddLogDensity(Sum(truncated.LogDensities([0.25, 3])));
            // The density is a difference of terms near 800, so it loses three digits.
            Assert.Equal(Expected, Density.Evaluate(model, -80)[0], 1e-11);
        }
    }

    [Fact]
    public void BothFunctionsKeepTheElementNamesAndRefuseNull()
    {
        var model = new Model();
        var x = model.FreeParameter("x", new Dimension("site", ["a", "b"]));
        var reversed = new Dimension("site", ["b", "a"]);
        foreach (var result in new[] { Phi(x), LogPhi(x), Log(Phi(x)) })
        {
            Assert.Throws<ArgumentException>("dimension", () => model.Deterministic("result", result, reversed));
        }

        Assert.Throws<ArgumentNullException>("value", () => Phi(null!));
        Assert.Throws<ArgumentNullException>("value", () => LogPhi(null!));
    }

    [Fact]
    public void SignalDetectionMatchesTheIntegratedPosterior()
    {
        // Add up the density itself over a grid, so that no sampling error can hide a difference. The reference
        // integrates its own formula. Points this close give both sums their full precision.
        const double Step = 1.0 / 16;
        var reference = s_data.GetProperty("signalDetection");
        var target = SignalDetection(reference).Compile();
        double total = 0, sensitivity = 0, bias = 0;
        var gradient = new double[2];
        for (var d = -0.5; d <= 3.5; d += Step)
        {
            for (var b = -0.5; b <= 1.5; b += Step)
            {
                var weight = Math.Exp(target.Evaluate([d, b], gradient));
                total += weight;
                sensitivity += weight * d;
                bias += weight * b;
            }
        }

        Assert.Equal(Number(reference, "sensitivity"), sensitivity / total, 1e-12);
        Assert.Equal(Number(reference, "bias"), bias / total, 1e-12);
        Assert.Equal(Number(reference, "logEvidence"), Math.Log(total * Step * Step), 1e-12);
        // Issue 1431 gives the same results to five decimal places.
        Assert.Equal([1.46667, 0.48270, -8.69349],
            [Math.Round(sensitivity / total, 5), Math.Round(bias / total, 5), Math.Round(Math.Log(total * Step * Step), 5)]);
        GraphTests.CheckGradient(target, [1.2, 0.3], 1e-6);
    }

    // The seed, the chain lengths, the false alarm rate and the limits on mixing were fixed before the first comparison,
    // and follow NegativeBinomialPosteriorTests. If a check fails, look for the cause. Another seed would hide it.
    [Fact]
    [Trait("Tier", "Slow")]
    public void DrawsOfSignalDetectionMatchTheIntegratedPosterior()
    {
        const double FalseAlarmRate = 0.001;
        string[] names = ["sensitivity", "bias"];
        var threshold = NormalDistribution.Standard.UpperQuantile(FalseAlarmRate / names.Length / 2);
        var reference = s_data.GetProperty("signalDetection");
        var options = new NutsOptions(20261229) { Chains = 4, Warmup = 1000, Draws = 20_000 };
        var posterior = SignalDetection(reference).Sample(options, cancellationToken: TestContext.Current.CancellationToken);
        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture,
            $"Seed {options.Seed}. {posterior.Divergences} divergences. At most {threshold:F2} standard errors.");
        var passes = posterior.Divergences == 0 && posterior.MaximumDepthHits == 0;
        foreach (var name in names)
        {
            var chains = posterior[name].ByChain(0);
            double[] draws = [.. chains.SelectMany(chain => chain)];
            var size = ChainDiagnostics.EffectiveSampleSize(chains);
            var rHat = ChainDiagnostics.RankNormalizedRHat(chains);
            var error = Stats.StandardDeviation<double>(draws) / Math.Sqrt(size);
            var difference = (Stats.Mean<double>(draws) - Number(reference, name)) / error;
            passes &= size >= 8000 && rHat <= 1.01 && Math.Abs(difference) <= threshold;
            report.AppendLine(CultureInfo.InvariantCulture,
                $"  {name,-12} {difference,6:F2}  ESS {size,6:F0}  R-hat {rHat:F4}");
        }

        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.True(passes, report.ToString());
    }

    private static Model SignalDetection(JsonElement reference)
    {
        var trials = reference.GetProperty("trials").GetInt32();
        var model = new Model();
        var d = model.Parameter("sensitivity", new Normal(1, 1));
        var b = model.Parameter("bias", new Normal(0, 1));
        model.Observe("hits", new Binomial(Phi((d / 2) - b)),
            Response.Binomial([reference.GetProperty("hits").GetInt32()], trials));
        model.Observe("falseAlarms", new Binomial(Phi((-d / 2) - b)),
            Response.Binomial([reference.GetProperty("falseAlarms").GetInt32()], trials));
        return model;
    }

    private static double Number(JsonElement entry, string name) => entry.GetProperty(name).GetDouble();

    private static double[] Evaluate(Func<Expr, Expr> function, double x)
    {
        var model = new Model();
        model.AddLogDensity(Sum(function(model.FreeParameter("x"))));
        return Density.Evaluate(model, x);
    }

    // The scales are the sizes of what a result adds up. Without them, they are the sizes of the results.
    private static void Check(Func<Expr, Expr> function, double x, double value, double slope, double? valueScale = null,
        double? slopeScale = null)
    {
        var actual = Evaluate(function, x);
        Assert.Equal(value, actual[0], Allowed(valueScale ?? Math.Abs(value)));
        Assert.Equal(slope, actual[1], Allowed(slopeScale ?? Math.Abs(slope)));

        // A subnormal number has fewer digits, so allow its last step.
        static double Allowed(double scale) => scale == 0 || double.IsNormal(scale) ? Tolerance * scale : double.Epsilon;
    }

    private static void Rejects(Func<Expr, Expr> function, double x) =>
        Assert.Equal([double.NegativeInfinity, double.NaN], Evaluate(function, x));

    private sealed record Case(double X, double Probability, double Density, double Logarithm, double Slope);
}
