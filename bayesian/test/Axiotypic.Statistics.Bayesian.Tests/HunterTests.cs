// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class HunterTests
{
    // C45-synthetic. Each row is a different hunter. See ReferenceValues for the independent calculation.
    private static readonly int[] s_ages = Blocks(30, 40, 50);
    private static readonly int[] s_trips = Blocks(20, 33, 50);
    private static readonly int[] s_counts =
    [
        0, 1, 1, 2, 2, 3, 3, 3, 4, 5, 7, 10,
        2, 3, 4, 5, 6, 7, 7, 8, 9, 10, 12, 14, 16, 21,
        1, 2, 3, 4, 5, 5, 6, 7, 8, 10, 13, 18,
    ];

    private static int[] Blocks(int first, int middle, int last) =>
        [.. Enumerable.Repeat(first, 12), .. Enumerable.Repeat(middle, 14), .. Enumerable.Repeat(last, 12)];

    private static Model Build(int[] ages, int[] trips, int[] counts, bool centered)
    {
        var exposure = Offset.LogExposure<int>(trips);
        var years = Expr.Constant<int>(ages) - ages.Average();
        var model = new Model();
        var prior = new Normal(0, Math.Sqrt(1000));
        var intercept = model.Parameter("intercept", prior);
        var slope = model.Parameter("slope", prior);
        var quadratic = model.Parameter("quadratic", prior);
        var eta = intercept + (slope * years) + (quadratic * years * years);

        var precision = model.Parameter("precision", new Gamma(shape: 0.001, rate: 0.001));
        var sd = model.Deterministic("sd", 1 / Functions.Sqrt(precision));
        var hunters = new Dimension("hunter", ages.Length);
        var effect = centered
            ? model.Parameter("effect", new Normal(0, sd), hunters)
            : model.Deterministic("effect", sd * model.Parameter("z", new Normal(0, 1), hunters));
        var logCount = Expr.Constant(exposure.Values) + eta + effect;
        model.Observe("counts", new Poisson(Functions.Exp(logCount)), Response.Poisson(counts));

        // The first hunter and a new hunter of the same age each take ten more trips.
        Predict(model, eta[0], effect[0], sd, 10);
        return model;
    }

    private static void Predict(Model model, Expr eta, Expr knownEffect, Expr sd, int trips)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trips);
        var fresh = model.Parameter("fresh", new Normal(0, 1));
        var knownRate = model.Deterministic("knownRate", Functions.Exp(eta + knownEffect));
        var newRate = model.Deterministic("newRate", Functions.Exp(eta + (sd * fresh)));
        model.Deterministic("marginalRate", Functions.Exp(eta + (sd * sd / 2)));
        model.Outcome("known", new Poisson(trips * knownRate), 1);
        model.Outcome("new", new Poisson(trips * newRate), 1);
    }

    [Theory]
    [InlineData(true, -152.20529834237067)]
    [InlineData(false, -178.5448912036486)]
    public void C45TheJointDensityUsesYearsTripsAndLogPrecision(bool centered, double expected)
    {
        Assert.Equal(38, s_counts.Length);
        Assert.Equal(1302, s_trips.Sum());
        Assert.Equal(40, s_ages.Average());
        var target = Build(s_ages, s_trips, s_counts, centered).Compile();
        double[] point = [-1.5, 0.02, -0.006, Math.Log(4), centered ? -0.25 : -0.5, .. new double[38]];
        var gradient = new double[point.Length];
        Assert.Equal(expected, target.Evaluate(point, gradient), 1e-10);

        // The zero count still contributes minus its expected count to the log-rate score.
        var score = -20 * Math.Exp(-1.5 - 0.2 - 0.6 - 0.25);
        Assert.Equal(centered ? score + 1 : (score + 1) / 2, gradient[4], 1e-10);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void C45ExposureMustBePositiveEvenForAZeroCount(int trips)
    {
        Assert.Throws<ArgumentException>(() => Build(s_ages, [trips, .. s_trips[1..]], s_counts, centered: true));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(trips), () => Predict(new Model(), 0, 0, 1, trips));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void C03EqualMeansAndVariancesDoNotMakeTheTwoMixturesInterchangeable()
    {
        // At fixed hyperparameters, match the first two moments of the random count intensity to Gamma(2, 1).
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var variance = Math.Log(1.5);
        Predict(model, Math.Log(0.2) - (variance / 2), Math.Log(2), Math.Sqrt(variance), 10);
        model.Outcome("gamma", new NegativeBinomial(2, 2), 1);
        model.Outcome("fixed", new Poisson(2), 1);
        var draws = model.SamplePrior(50_000, 303, token);
        var means = model.PredictExpectedResponse(draws, token);
        var counts = model.Simulate(draws, 304, token);

        Assert.Equal(0.2, draws["marginalRate"].Draws()[0], 1e-12);
        Assert.Equal(4 / Math.Sqrt(1.5), means["known"].Draws()[0], 1e-12);
        var intensities = means["new"].Draws();
        Assert.Equal(2, intensities.Average(), 0.05);
        Assert.Equal(2, Stats.Variance<double>(intensities), 0.25);
        Check("fixed", 2, Math.Exp(-2));
        Check("gamma", 4, 0.25);
        Check("new", 4, 0.2289163806762373);

        void Check(string name, double countVariance, double zeroProbability)
        {
            var y = counts[name].Draws();
            Assert.Equal(2, y.Average(), 0.05);
            Assert.Equal(countVariance, Stats.Variance<double>(y), 0.35);
            Assert.Equal(zeroProbability, y.Count(value => value == 0) / (double)y.Length, 0.009);
        }
    }

    [Theory]
    [InlineData(true, 4501)]
    [InlineData(false, 4502)]
    [Trait("Tier", "Slow")]
    public void C45BothParameterizationsRecoverTheIntegratedPosterior(bool centered, int seed)
    {
        var token = TestContext.Current.CancellationToken;
        var model = Build(s_ages, s_trips, s_counts, centered);
        var options = new NutsOptions((ulong)seed) { Chains = 4, Warmup = 1000, Draws = 20_000 };
        // A random start near 1 for a coefficient per year squared can multiply the rate by exp(100).
        var target = model.Compile();
        var starts = Enumerable.Range(0, options.Chains).Select(chain =>
        {
            var position = new double[target.CoordinateCount];
            position[0] = -2 + (0.2 * chain);
            position[2] = -0.003 * chain;
            position[3] = 0.5 * chain;
            return position;
        }).ToArray();
        var fit = target.Sample(options, starts, token);
        Assert.Equal(0, fit.Divergences);
        Assert.Equal(0, fit.MaximumDepthHits);
        Check("quadratic", -0.00589859350448, 1e-9);
        Check("sd", 0.56023112039, 1e-6);

        var expected = model.PredictExpectedResponse(fit, token);
        var simulated = model.Simulate(fit, 4503, token);
        var original = expected["counts"].Draws(0);
        var returning = expected["known"].Draws();
        for (var i = 0; i < original.Length; i++)
        {
            Assert.Equal(original[i] / 2, returning[i], 1e-10);
        }

        foreach (var name in new[] { "known", "new" })
        {
            var mean = expected[name].Draws();
            var count = simulated[name].Draws();
            // Conditional on the rates, independent Poisson counts have variance equal to their mean.
            Assert.InRange(Math.Abs(count.Sum() - mean.Sum()), 0, 5 * Math.Sqrt(mean.Sum()));
        }

        void Check(string name, double reference, double allowance)
        {
            var summary = fit[name].Summary(0, 0.9, token);
            var report = string.Create(CultureInfo.InvariantCulture,
                $"Seed {seed}, {name} {summary.Mean:G9}, MCSE {summary.MonteCarloStandardError:G4}, " +
                $"R-hat {summary.RankNormalizedRHat:F4}, bulk ESS {summary.BulkEffectiveSampleSize:F0}, " +
                $"tail ESS {summary.TailEffectiveSampleSize:F0}");
            TestContext.Current.TestOutputHelper?.WriteLine(report);
            Assert.True(summary.RankNormalizedRHat <= 1.01 && summary.BulkEffectiveSampleSize >= 8000
                && summary.TailEffectiveSampleSize >= 8000, report);
            Assert.True(Math.Abs(summary.Mean - reference) <= (4 * summary.MonteCarloStandardError) + allowance, report);
        }
    }
}
