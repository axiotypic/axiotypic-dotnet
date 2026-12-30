// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Bayesian.ReplicationFixture;
using static Axiotypic.Statistics.Bayesian.ReplicationSimulation;

namespace Axiotypic.Statistics.Bayesian;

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
        Assert.Equal(-1.85, Stats.Quantile<double>(differences, 0.025), 1e-12);
        Assert.Equal(9.85, Stats.Quantile<double>(differences, 0.975), 1e-12);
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
            Assert.Equal(Stats.Quantile<double>(all, 0.025), result[2], 1e-12);
            Assert.Equal(Stats.Quantile<double>(all, 0.975), result[3], 1e-12);
        }
    }

    [Fact]
    public void TheSpreadOfOneEstimateDiffersFromTheErrorOfTheAverage()
    {
        var (mean, spread, error) = Moments([1, 2, 3, 4]);
        Assert.Equal(2.5, mean);
        Assert.Equal(Math.Sqrt(5d / 3), spread, 1e-14);
        Assert.Equal(Math.Sqrt(5d / 12), error, 1e-14);
        Assert.Equal((0.9, 0d, 0d), Moments([.. Enumerable.Repeat(0.9, Repeats)]));
    }

    private static double[] Target(NormalDistribution normal) =>
        [normal.Mean, normal.UpperProbability(0), normal.Quantile(0.025), normal.Quantile(0.975)];

    private static double[] Empirical(double[] values) =>
        [values.Average(), values.Count(v => v > 0) / (double)values.Length,
            Stats.Quantile<double>(values, 0.025), Stats.Quantile<double>(values, 0.975)];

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
            var (mean, _, error) = Moments([.. skewed.Select(r => r[i])]);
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

        var fit = Healthy(10000);
        Assert.Null(Problem(fit));
        Assert.NotNull(Problem(fit with { Divergences = 1 }));
        Assert.NotNull(Problem(fit with { Values = [1, 7999d / 8000, -1, 3] }));
        Assert.NotNull(Problem(fit with { Values = [1, 1, -1, 3] }));
        Assert.NotNull(Problem(fit with { Values = [double.NaN, 0.9, -1, 3] }));
        var poorTail = s_diagnostic with { TailEffectiveSampleSize = 2 };
        Assert.NotNull(Problem(fit with { Diagnostics = [poorTail, .. fit.Diagnostics[1..]] }));

        var runs = HealthyRuns();
        Assert.Equal("Unresolved", Screen(runs)[1].Decision);
        runs[17] = Run(schedule[17], (_, _) => throw new InvalidOperationException("Failed chain"));
        Assert.Equal(Repeats, runs.Length);
        Assert.NotNull(runs[17].Original.Failure);
        Assert.NotNull(runs[17].Replication.Failure);
        Assert.Equal("Unresolved", Decision(Screen(runs)));
        Assert.Empty(Screen(runs[..^1]));
    }

    private static readonly ElementSummary s_diagnostic = new("theta", 1, 1, -1, 3, 1000, 1)
    {
        RankNormalizedRHat = 1,
        BulkEffectiveSampleSize = 1000,
        TailEffectiveSampleSize = 900
    };

    private static Fit Healthy(ulong seed) => new(seed, [1, 0.9, -1, 3], 0, 0, [1, 1, 1, 1], [.. Enumerable.Repeat(s_diagnostic, 7)], null);

    private static Repeat[] HealthyRuns() =>
        [.. Schedule().Select(p => new Repeat(Healthy(p.Original), Healthy(p.Replication), [0, 0.5, -2, 2], null))];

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
        SaveReport("replication-release.json", new { Alpha, Critical, Schedule = schedule, Repeats = repeats, Checks = checks, Decision = decision });
        Assert.Equal("Pass", decision);
    }

    /// <summary>
    /// The same pairs, checks and limits for the two methods of an analysis plan. Every record and every set of draws is
    /// saved and loaded again before anything reads it.
    /// </summary>
    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void TheMethodsOfAnAnalysisPlanAgainstContinuousReferences()
    {
        var schedule = Schedule();
        Assert.True(Disjoint(schedule));
        var plan = Plan(CoefficientPrior.IndependentNormal(0, 1), new() { Chains = 4, Warmup = 1000, Draws = 2000 });
        var records = new Dictionary<ulong, RunRecord>();
        var draws = new Dictionary<ulong, Posterior>();
        var repeats = schedule.Select(pair => Run(pair, (_, options) => SampleStudy(plan, pair, options.Seed, records, draws), Estimands)).ToArray();
        var checks = Screen(repeats);
        var decision = Decision(checks);

        // A pair without a change keeps its reasons, so the report says which seeds have none.
        var comparisons = schedule.Select(pair => (
            Wald: FrequentistComparison.Independent(records[pair.Original], records[pair.Replication], ReplicationStudy.Wald, ReplicationStudy.Effect),
            Nuts: BayesianComparison.Independent(records[pair.Original], draws.GetValueOrDefault(pair.Original), records[pair.Replication],
                draws.GetValueOrDefault(pair.Replication), ReplicationStudy.Nuts, ReplicationStudy.Effect))).ToArray();
        SaveReport("replication-plan-release.json", new
        {
            Alpha,
            Critical,
            Schedule = schedule,
            Repeats = repeats,
            Changes = comparisons.Select(item => new { Values = Values(item.Nuts.Change), Issues = item.Nuts.Issues.Select(issue => issue.ToString()) }),
            Checks = checks,
            Decision = decision,
        });
        Assert.Equal("Pass", decision);

        var wald = Reference("wald");
        foreach (var (repeat, pair, comparison) in repeats.Zip(schedule, comparisons))
        {
            // The harness and the library each have their own way to find a quantile of all pairs of draws.
            Close(repeat.Original.Values, Values(comparison.Nuts.OriginalEffect));
            Close(repeat.Replication.Values, Values(comparison.Nuts.ReplicationEffect));
            Close(repeat.Change, Values(comparison.Nuts.Change));

            // The Wald method draws no random numbers, so each pair gives the change from R.
            var change = comparison.Wald.Change!;
            Assert.Equal([wald[8], wald[10], wald[11]], [change.Estimate, change.Lower, change.Upper], (x, y) => Math.Abs(x - y) <= 1e-7);

            void Close(double[] expected, double[] actual) => Assert.Equal(expected, actual, (x, y) => Math.Abs(x - y) <= 1e-12);
        }

        static double[] Values(ReportedEffect? effect) => effect is not null && effect.Details.TryGetNumber("probabilityPositive", out var positive)
            ? [effect.Estimate, positive, effect.Lower, effect.Upper] : [];
    }

    [Fact]
    public void AFitThatFailsStaysInItsRecordAndLeavesTheScreenWithoutAResult()
    {
        // The square of the distance from this prior mean is too large for a double, so no chain finds a start.
        var pair = Schedule()[17];
        var records = new Dictionary<ulong, RunRecord>();
        var plan = Plan(CoefficientPrior.IndependentNormal(1e200, 1), new() { Warmup = 10, Draws = 10 });
        var repeat = Run(pair, (_, options) => SampleStudy(plan, pair, options.Seed, records, []), Estimands);
        foreach (var (seed, fit) in new[] { (pair.Original, repeat.Original), (pair.Replication, repeat.Replication) })
        {
            var record = records[seed];
            Assert.Equal((RunStatus.Partial, seed), (record.Status, record.Request.Seed));
            var outcome = record.Outcomes.Single(outcome => outcome.MethodId == ReplicationStudy.Nuts);
            Assert.Equal(MethodStatus.Failed, outcome.Status);
            Assert.Equal(seed, fit.Seed);
            Assert.Contains(outcome.Reason!, fit.Failure, StringComparison.Ordinal);
        }

        var comparison = BayesianComparison.Independent(records[pair.Original], null, records[pair.Replication], null, ReplicationStudy.Nuts, ReplicationStudy.Effect);
        Assert.Null(comparison.Change);
        Assert.Equal([RunIssueCode.EstimateUnavailable, RunIssueCode.EstimateUnavailable], comparison.Issues.Select(issue => issue.Code));
        Assert.Empty(repeat.Change);
        Assert.NotNull(repeat.Failure);

        // The other 31 pairs are good. One failure still leaves the screen without a check.
        var runs = HealthyRuns();
        Assert.Equal(12, Screen(runs).Length);
        runs[17] = repeat;
        Assert.Empty(Screen(runs));
    }

    private const string Estimands = "estimands";

    private static AnalysisPlan Plan(CoefficientPrior prior, NutsRecipe recipe) =>
        AnalysisPlan.Create("task-success", ReplicationStudy.Formula(Center.At(10)))
            .WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
            .WithEstimand(Estimand.LogOddsRatio(ReplicationStudy.Effect, ReplicationStudy.At(12, "B"), ReplicationStudy.At(12, "A")))
            .WithMethod(WaldLogit.Plan(ReplicationStudy.Wald, new CountFitOptions { MaxIterations = 50, Tolerance = 1e-9 }, 0.95, ReplicationStudy.Effect))
            .WithMethod(BayesianLogit.Plan(ReplicationStudy.Nuts, prior, recipe, 0.95, ReplicationStudy.Effect));

    /// <summary>Runs both methods on one study of a pair, and keeps the record even if the sampler fails.</summary>
    private static Posterior SampleStudy(AnalysisPlan plan, Pair pair, ulong seed, Dictionary<ulong, RunRecord> records, Dictionary<ulong, Posterior> draws)
    {
        var token = TestContext.Current.CancellationToken;
        var isReplication = seed == pair.Replication;
        var request = isReplication ? RunRequest.Replicate(records[pair.Original], seed, "Synthetic studies with separate trials") : RunRequest.Original(seed);
        var (cells, grid) = isReplication ? (ReplicationStudy.Replication, ReplicationStudy.ReplicationRequest.ExpectedGrid!)
            : (ReplicationStudy.Original, ReplicationStudy.OriginalRequest.ExpectedGrid!);
        var bound = plan.Bind(ReplicationStudy.Data(cells, isReplication ? "replication" : "original"), request.WithExpectedGrid(grid));
        var run = bound.StartRun();
        run.Record(WaldLogit.Run(bound, ReplicationStudy.Wald, token).Outcome);
        var sampled = BayesianLogit.Run(bound, ReplicationStudy.Nuts, cancellationToken: token);
        run.Record(sampled.Outcome);
        using var record = new MemoryStream();
        run.Finish().Save(record);
        record.Position = 0;
        records.Add(seed, RunRecord.Load(record));
        if (sampled.Posterior is null)
        {
            throw new InvalidOperationException(sampled.Outcome.Reason);
        }

        using var file = new MemoryStream();
        sampled.Posterior.Save(file);
        file.Position = 0;
        var loaded = ParameterDraws.Load<Posterior>(file);
        draws.Add(seed, loaded);
        return loaded;
    }

    private static void SaveReport(string name, object report)
    {
        var path = Path.Combine(AppContext.BaseDirectory, name);
        File.WriteAllText(path, JsonSerializer.Serialize(report, s_reportOptions));
        TestContext.Current.TestOutputHelper?.WriteLine(path);
    }
}
