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
        var plan = Plan(CoefficientPrior.IndependentNormal(0, 1), new() { Chains = 4, Warmup = 1000, Draws = 2000, Checks = Limits });
        var studies = new Studies(plan);
        var repeats = schedule.Select(pair => Run(pair, (_, options) => studies.Sample(pair, options.Seed), Estimands)).ToArray();
        var checks = Screen(repeats);
        var comparisons = schedule.Zip(repeats, studies.Compare).ToArray();
        var decision = Decide(Decision(checks), comparisons);
        SaveReport("replication-plan-release.json", new
        {
            Alpha,
            Critical,
            Schedule = schedule,
            Repeats = repeats,
            Comparisons = comparisons,
            Checks = checks,
            Decision = decision,
        });
        Assert.Equal("Pass", decision);
    }

    [Fact]
    public void TheDecisionCoversBothComparisonsOfEachPair()
    {
        // Few draws and wide limits. The screen of the 32 pairs does not take part.
        var pair = Schedule()[0];
        var (repeat, good, studies) = Compare(maxRHat: 3);
        Assert.Empty(good.Missing);
        Assert.Empty(good.Different);
        Assert.Equal("Pass", Decide("Pass", [good]));
        Assert.Equal("Investigate", Decide("Investigate", [good]));
        Assert.Equal("Unresolved", Decide("Unresolved", [good]));

        // No fit has an R-hat of exactly 1, so the comparison holds back the change.
        var (_, withheld, _) = Compare(maxRHat: 1);
        Assert.Empty(withheld.Change);
        Assert.Contains(withheld.Missing, reason => reason.StartsWith("nuts: EstimateNotComparable: ", StringComparison.Ordinal));
        Assert.Equal(good.WaldChange, withheld.WaldChange);
        Assert.Equal("Unresolved", Decide("Pass", [good, withheld]));

        // The harness expects another number, as if the library had made an error.
        var different = studies.Compare(pair, repeat with { Change = [repeat.Change[0] + 1e-9, .. repeat.Change[1..]] });
        Assert.StartsWith("nuts, change: ", Assert.Single(different.Different), StringComparison.Ordinal);
        Assert.Equal("Investigate", Decide("Pass", [good, different]));
        Assert.Equal("Unresolved", Decide("Pass", [different, withheld]));

        (Repeat, PlanComparison, Studies) Compare(double maxRHat)
        {
            var recipe = new NutsRecipe { Warmup = 100, Draws = 60, Checks = new SamplingCheckOptions(maxRHat, 0, 0, 1000, 1000) };
            var studies = new Studies(Plan(CoefficientPrior.IndependentNormal(0, 1), recipe));
            var repeat = Run(pair, (_, options) => studies.Sample(pair, options.Seed), Estimands);
            return (repeat, studies.Compare(pair, repeat), studies);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARecordThatDoesNotLoadIsReportedWithItsSeedAndItsError(bool isReplication)
    {
        var pair = Schedule()[0];
        var broken = isReplication ? pair.Replication : pair.Original;
        var studies = new Studies(Plan(CoefficientPrior.IndependentNormal(0, 1), new() { Warmup = 10, Draws = 10 }),
            (seed, bytes) => seed == broken ? bytes[..(bytes.Length / 2)] : bytes);
        var repeat = Run(pair, (_, options) => studies.Sample(pair, options.Seed), Estimands);
        var comparison = studies.Compare(pair, repeat);
        Assert.Equal(pair, comparison.Pair);
        Assert.Empty(comparison.WaldChange);
        Assert.Empty(comparison.Change);
        Assert.Contains(comparison.Missing, reason => reason.StartsWith($"Seed {broken}: {typeof(FormatException).FullName}", StringComparison.Ordinal));

        // Nothing can replicate a study without its record. The second failure says so and does not hide the first.
        Assert.Equal(isReplication ? 1 : 2, comparison.Missing.Length);
        Assert.Equal(!isReplication, comparison.Missing[^1].Contains($"The record of seed {pair.Original} is missing", StringComparison.Ordinal));
        Assert.Equal("Unresolved", Decide("Pass", [comparison]));
    }

    [Fact]
    public void AFitThatFailsStaysInItsRecordAndLeavesTheScreenWithoutAResult()
    {
        // The square of the distance from this prior mean is too large for a double, so no chain finds a start.
        var pair = Schedule()[17];
        var studies = new Studies(Plan(CoefficientPrior.IndependentNormal(1e200, 1), new() { Warmup = 10, Draws = 10 }));
        var repeat = Run(pair, (_, options) => studies.Sample(pair, options.Seed), Estimands);
        foreach (var (seed, fit) in new[] { (pair.Original, repeat.Original), (pair.Replication, repeat.Replication) })
        {
            var record = studies.Records[seed];
            Assert.Equal((RunStatus.Partial, seed), (record.Status, record.Request.Seed));
            var outcome = record.Outcomes.Single(outcome => outcome.MethodId == ReplicationStudy.Nuts);
            Assert.Equal(MethodStatus.Failed, outcome.Status);
            Assert.Equal(seed, fit.Seed);
            Assert.Contains(outcome.Reason!, fit.Failure, StringComparison.Ordinal);
        }

        // The Wald method did not fail, so its change is there.
        var comparison = studies.Compare(pair, repeat);
        Assert.Empty(comparison.Change);
        Assert.Equal(3, comparison.WaldChange.Length);
        Assert.Equal(2, comparison.Missing.Count(reason => reason.StartsWith("nuts: EstimateUnavailable: ", StringComparison.Ordinal)));
        Assert.Equal("Unresolved", Decide("Pass", [comparison]));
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

    /// <summary>What the two comparisons of a pair gave.</summary>
    /// <param name="Pair">The seeds.</param>
    /// <param name="WaldChange">The Wald change and its limits, or nothing.</param>
    /// <param name="Change">The change of the posterior mean, its probability and its limits, or nothing.</param>
    /// <param name="Missing">Why there is no change.</param>
    /// <param name="Different">Each result that is not the expected one.</param>
    private sealed record PlanComparison(Pair Pair, double[] WaldChange, double[] Change, string[] Missing, string[] Different);

    /// <summary>Adds the comparisons to the decision of the screen. A missing change counts before a wrong one.</summary>
    private static string Decide(string checks, IReadOnlyCollection<PlanComparison> comparisons) =>
        checks == "Unresolved" || comparisons.Any(item => item.Missing.Length > 0) ? "Unresolved"
            : comparisons.Any(item => item.Different.Length > 0) ? "Investigate" : checks;

    /// <summary>Runs both methods of a plan on each study, and keeps each record and each set of draws that it could load again.</summary>
    private sealed class Studies(AnalysisPlan plan, Func<ulong, byte[], byte[]>? damage = null)
    {
        private readonly Dictionary<ulong, Posterior> _draws = [];

        internal Dictionary<ulong, RunRecord> Records { get; } = [];

        /// <summary>Samples one study of a pair. The record is there even if the sampler fails.</summary>
        internal Posterior Sample(Pair pair, ulong seed)
        {
            var token = TestContext.Current.CancellationToken;
            var isReplication = seed == pair.Replication;
            var request = !isReplication ? RunRequest.Original(seed)
                : Records.TryGetValue(pair.Original, out var original) ? RunRequest.Replicate(original, seed, "Synthetic studies with separate trials")
                : throw new InvalidOperationException($"The record of seed {pair.Original} is missing, so nothing can replicate it.");
            var (cells, grid) = isReplication ? (ReplicationStudy.Replication, ReplicationStudy.ReplicationRequest.ExpectedGrid!)
                : (ReplicationStudy.Original, ReplicationStudy.OriginalRequest.ExpectedGrid!);
            var bound = plan.Bind(ReplicationStudy.Data(cells, isReplication ? "replication" : "original"), request.WithExpectedGrid(grid));
            var run = bound.StartRun();
            run.Record(WaldLogit.Run(bound, ReplicationStudy.Wald, token).Outcome);
            var sampled = BayesianLogit.Run(bound, ReplicationStudy.Nuts, cancellationToken: token);
            run.Record(sampled.Outcome);
            using var saved = new MemoryStream();
            run.Finish().Save(saved);
            using var file = new MemoryStream(damage?.Invoke(seed, saved.ToArray()) ?? saved.ToArray());
            Records.Add(seed, RunRecord.Load(file));
            if (sampled.Posterior is null)
            {
                throw new InvalidOperationException(sampled.Outcome.Reason);
            }

            using var draws = new MemoryStream();
            sampled.Posterior.Save(draws);
            draws.Position = 0;
            var loaded = ParameterDraws.Load<Posterior>(draws);
            _draws.Add(seed, loaded);
            return loaded;
        }

        /// <summary>Compares the two studies of a pair, and checks the result against R and against the harness.</summary>
        internal PlanComparison Compare(Pair pair, Repeat repeat)
        {
            if (!Records.TryGetValue(pair.Original, out var original) || !Records.TryGetValue(pair.Replication, out var replication))
            {
                return new(pair, [], [], [.. new[] { repeat.Original, repeat.Replication }.Where(fit => !Records.ContainsKey(fit.Seed))
                    .Select(fit => $"Seed {fit.Seed}: {fit.Failure}")], []);
            }

            List<string> missing = [], different = [];
            var wald = FrequentistComparison.Independent(original, replication, ReplicationStudy.Wald, ReplicationStudy.Effect);
            var nuts = BayesianComparison.Independent(original, _draws.GetValueOrDefault(pair.Original), replication,
                _draws.GetValueOrDefault(pair.Replication), ReplicationStudy.Nuts, ReplicationStudy.Effect);
            AddMissing(ReplicationStudy.Wald, wald.Change, wald.Issues);
            AddMissing(ReplicationStudy.Nuts, nuts.Change, nuts.Issues);

            // The Wald method draws no random numbers, so each pair gives the change from R.
            var expected = Reference("wald");
            double[] waldChange = wald.Change is { } change ? [change.Estimate, change.Lower, change.Upper] : [];
            AddDifferent("wald, change", [expected[8], expected[10], expected[11]], waldChange, 1e-7);

            // The harness and the library each have their own way to find a quantile of all pairs of draws.
            AddDifferent("nuts, original", repeat.Original.Values, Values(nuts.OriginalEffect), 1e-12);
            AddDifferent("nuts, replication", repeat.Replication.Values, Values(nuts.ReplicationEffect), 1e-12);
            AddDifferent("nuts, change", repeat.Change, Values(nuts.Change), 1e-12);
            return new(pair, waldChange, Values(nuts.Change), [.. missing], [.. different]);

            void AddMissing(string method, ReportedEffect? change, IReadOnlyList<RunIssue> issues)
            {
                if (change is null)
                {
                    missing.AddRange(issues.Where(issue => issue.IsBlocking).Select(issue => $"{method}: {issue.Code}: {issue.Message}"));
                }
            }

            // The list above has each result that is missing.
            void AddDifferent(string name, double[] expected, double[] actual, double tolerance)
            {
                if (actual.Length > 0 && !expected.SequenceEqual(actual, EqualityComparer<double>.Create((x, y) => Math.Abs(x - y) <= tolerance)))
                {
                    different.Add($"{name}: expected {JsonSerializer.Serialize(expected)}, found {JsonSerializer.Serialize(actual)}");
                }
            }
        }

        private static double[] Values(ReportedEffect? effect) => effect is not null && effect.Details.TryGetNumber("probabilityPositive", out var positive)
            ? [effect.Estimate, positive, effect.Lower, effect.Upper] : [];
    }

    private static void SaveReport(string name, object report)
    {
        var path = Path.Combine(AppContext.BaseDirectory, name);
        File.WriteAllText(path, JsonSerializer.Serialize(report, s_reportOptions));
        TestContext.Current.TestOutputHelper?.WriteLine(path);
    }
}
