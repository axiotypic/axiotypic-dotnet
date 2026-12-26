// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;
using static Axiotypic.Bayesian.ReplicationFixture;
using static Axiotypic.Bayesian.ReplicationSimulation;

namespace Axiotypic.Bayesian;

public sealed class ReplicationSimulationTests
{
    private static readonly JsonSerializerOptions s_reportOptions = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    [Fact]
    public void ContinuousBenchmarksAgreeOnAllThreeGrids()
    {
        double[] published =
        [
            0.916897163, 0.879621553, -0.603784498, 2.488215560,
            1.018959532, 0.996712708, 0.278744512, 1.788526405,
            0.102062369, 0.549334335, -1.635376432, 1.804361301
        ];
        var main = Reference("main");
        var sensitivity = Sensitivity();
        for (var i = 0; i < published.Length; i++)
        {
            Assert.Equal(published[i], main[i], 5e-10);
            var limit = (i % 4) switch { 0 => 1e-10, 1 => 0.0000071, _ => 0.000054 };
            Assert.InRange(sensitivity[i], 0, limit);
        }
    }

    [Fact]
    public void ProductUsesEveryDifferenceIncludingZero()
    {
        double[] a = [0, 2];
        double[] b = [0, 10];
        var differences = b.SelectMany(r => a.Select(o => r - o)).Order().ToArray();
        Assert.Equal([-2d, 0, 8, 10], differences);
        Assert.Equal(-1.85, SpanPrimitives.Quantile<double>(differences, 0.025), 1e-12);
        Assert.Equal(9.85, SpanPrimitives.Quantile<double>(differences, 0.975), 1e-12);
        Assert.Equal(0.5, differences.Count(x => x > 0) / (double)differences.Length);
        Verify(a, b);
        Verify([7, -3, 0, 7, 4, -2], [4, 0, -3, 8, -10, 1, 10]);
        Verify([1, 1, 1], [1, 1]);
        Verify([0.1, -1e-15, -2.4], [-5, -5, 0, -7]);

        static void Verify(double[] first, double[] second)
        {
            var all = second.SelectMany(r => first.Select(o => r - o)).Order().ToArray();
            var result = Product(first, second);
            Assert.Equal(all.Average(), result[0], 1e-12);
            Assert.Equal(all.Count(v => v > 0) / (double)all.Length, result[1]);
            Assert.Equal(SpanPrimitives.Quantile<double>(all, 0.025), result[2], 1e-12);
            Assert.Equal(SpanPrimitives.Quantile<double>(all, 0.975), result[3], 1e-12);
        }
    }

    [Fact]
    public void TheSpreadOfOneEstimateDiffersFromTheErrorOfTheAverage()
    {
        var (mean, spread, error) = Statistics([1, 2, 3, 4]);
        Assert.Equal(2.5, mean);
        Assert.Equal(Math.Sqrt(5d / 3), spread, 1e-14);
        Assert.Equal(Math.Sqrt(5d / 12), error, 1e-14);
        Assert.Equal((0.9, 0d, 0d), Statistics([.. Enumerable.Repeat(0.9, Repeats)]));
    }

    private static double[] Target(NormalDistribution normal) =>
        [normal.Mean, normal.UpperProbability(0), normal.Quantile(0.025), normal.Quantile(0.975)];

    private static double[] Empirical(double[] values) =>
        [values.Average(), values.Count(v => v > 0) / (double)values.Length,
            SpanPrimitives.Quantile<double>(values, 0.025), SpanPrimitives.Quantile<double>(values, 0.975)];

    [Fact]
    public void IndependentNormalsGiveTheAnalyticDifferenceAndCalibrateTheScreen()
    {
        var first = new NormalDistribution(0.9, 0.8);
        var second = new NormalDistribution(1.02, 0.375);
        var difference = new NormalDistribution(0.12, double.Hypot(0.8, 0.375));
        double[] targets = [.. Target(first), .. Target(second), .. Target(difference)];
        var rows = new double[Repeats][];
        var skewed = new double[Repeats][];
        for (var i = 0; i < Repeats; i++)
        {
            var rng = new Philox(80000 + i);
            var a = new double[DrawCount];
            var b = new double[DrawCount];
            var skew = new double[DrawCount];
            for (var j = 0; j < DrawCount; j++)
            {
                a[j] = first.Sample(rng);
                b[j] = second.Sample(rng);
                skew[j] = Math.Exp(0.4 * NormalDistribution.Standard.Sample(rng)) - 1;
            }

            rows[i] = [.. Empirical(a), .. Empirical(b), .. Product(a, b)];
            skewed[i] = Empirical(skew);
        }

        var checks = Compare(rows, targets, new double[12]);
        Assert.Equal(12, checks.Length);
        Assert.All(checks, check => Assert.Equal("Pass", check.Decision));

        // Independent lognormal simulation for finite-sample bias in both tails.
        foreach (var i in new[] { 2, 3 })
        {
            var p = i == 2 ? 0.025 : 0.975;
            var endpoint = Math.Exp(0.4 * NormalDistribution.Standard.Quantile(p)) - 1;
            var (mean, _, error) = Statistics([.. skewed.Select(r => r[i])]);
            Assert.InRange(Math.Abs(mean - endpoint), 0, checks[i].BiasAllowance + Critical * error);
        }
    }

    [Fact]
    public void OverlapFailuresAndInsufficientInformationAreNeverAveragesOfSurvivors()
    {
        var schedule = Schedule();
        Assert.True(Disjoint(schedule));
        Assert.Equal(new Pair(10000, 10001), schedule[0]);
        Assert.Equal(new Pair(10062, 10063), schedule[^1]);
        Assert.False(Disjoint([schedule[1], .. schedule[1..]]));
        Assert.False(Disjoint([new(OriginalSeed, 10001), .. schedule[1..]]));

        var diagnostic = new ElementSummary("theta", 1, 1, -1, 3, 1000, 1)
        {
            RankNormalizedRHat = 1,
            BulkEffectiveSampleSize = 1000,
            TailEffectiveSampleSize = 900
        };
        Fit Healthy(ulong seed) => new(seed, [1, 0.9, -1, 3], 0, 0, [1, 1, 1, 1],
            [.. Enumerable.Repeat(diagnostic, 7)], null);
        var fit = Healthy(10000);
        Assert.Null(Problem(fit));
        Assert.NotNull(Problem(fit with { Divergences = 1 }));
        Assert.NotNull(Problem(fit with { Values = [1, 7999d / 8000, -1, 3] }));
        Assert.NotNull(Problem(fit with { Values = [1, 1, -1, 3] }));
        Assert.NotNull(Problem(fit with { Values = [double.NaN, 0.9, -1, 3] }));
        var poorTail = diagnostic with { TailEffectiveSampleSize = 2 };
        Assert.NotNull(Problem(fit with { Diagnostics = [poorTail, .. fit.Diagnostics[1..]] }));

        var runs = schedule.Select(p =>
            new Repeat(Healthy(p.Original), Healthy(p.Replication), [0, 0.5, -2, 2], null)).ToArray();
        Assert.Equal("Unresolved", Screen(runs)[1].Decision);
        runs[17] = Run(schedule[17], (_, _) => throw new InvalidOperationException("Failed chain"));
        Assert.Equal(Repeats, runs.Length);
        Assert.NotNull(runs[17].Original.Failure);
        Assert.NotNull(runs[17].Replication.Failure);
        Assert.Equal("Unresolved", Decision(Screen(runs)));
        Assert.Empty(Screen(runs[..^1]));
    }

    private static string Decision(CheckResult[] checks) =>
        checks.Length != 12 || checks.Any(c => c.Decision == "Unresolved") ? "Unresolved" :
        checks.All(c => c.Decision == "Pass") ? "Pass" : "Investigate";

    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void FixedCohortsAgainstContinuousReferences()
    {
        var schedule = Schedule();
        Assert.True(Disjoint(schedule));
        var repeats = schedule.Select(pair => Run(pair, Sample)).ToArray();
        var checks = Screen(repeats);
        var decision = Decision(checks);
        var report = new { Alpha, Critical, Schedule = schedule, Repeats = repeats, Checks = checks, Decision = decision };
        var path = Path.Combine(AppContext.BaseDirectory, "replication-release.json");
        File.WriteAllText(path, JsonSerializer.Serialize(report, s_reportOptions));
        TestContext.Current.TestOutputHelper?.WriteLine(path);
        Assert.Equal("Pass", decision);
    }
}
