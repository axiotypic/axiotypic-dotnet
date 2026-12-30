// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The C# half of a check that one language can replicate a study of the other, also when something is wrong with it.</summary>
/// <remarks>
/// The F# test project runs each step in a new process, and gives both languages one folder. One language runs
/// <see cref="Original"/>. The other gets the plan and the records, without the draws, and runs <see cref="Replicate"/>. Then
/// both run <see cref="Verify"/>. Run alone, each test uses its own folder and starts with the steps before it.
/// </remarks>
public sealed class ReplicationExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_POSTERIOR_EXCHANGE";
    private const string Evidence = "Other schools";
    private const string Unverified = "three-streams";

    /// <summary>One later study. ReplicationExchangeTests.fs has the same list.</summary>
    /// <param name="Name">The name of its files.</param>
    /// <param name="Earlier">The name of the files of the first study.</param>
    /// <param name="Seed">Its seed. That of each first study is 4101.</param>
    /// <param name="Cells">Its rows.</param>
    /// <param name="Block">Why the sampler must not start, or null if it runs.</param>
    /// <param name="WaldIssues">The issues of the comparison of the Wald estimates.</param>
    /// <param name="HasWaldChange">Whether that comparison gives a change.</param>
    /// <param name="NutsIssues">The issues of the comparison of the posteriors.</param>
    /// <param name="HasNutsChange">Whether that comparison gives a change.</param>
    private sealed record Case(string Name, string Earlier, ulong Seed, Cell[] Cells, RunIssueCode? Block,
        RunIssueCode[] WaldIssues, bool HasWaldChange, RunIssueCode[] NutsIssues, bool HasNutsChange);

    // The first study in another order and with other keys, and then with one other count.
    private static Cell[] Copied => [.. ReplicationStudy.Original.Reverse().Select((cell, i) => cell with { Id = $"new{i}" })];

    private static Cell[] Recounted => [.. Copied.Select((cell, i) => i == 0 ? cell with { Successes = cell.Successes - 1 } : cell)];

    private static Case[] Cases =>
    [
        new("independent", "original", 9203, Replication, null, [], true, [], true),
        new("reused-seed", "original", 4101, Replication, RunIssueCode.StreamOverlap, [], true,
            [RunIssueCode.EstimateUnavailable, RunIssueCode.StreamOverlap], false),

        // Two of the four chains have the random numbers of the first study.
        new("shared-chains", "two-chains", 4101, Replication, RunIssueCode.StreamOverlap, [RunIssueCode.PlanChanged], true,
            [RunIssueCode.PlanChanged, RunIssueCode.EstimateUnavailable, RunIssueCode.StreamOverlap], false),
        new("unknown-streams", "unknown", 9203, Replication, RunIssueCode.StreamIdentityUnknown, [], true,
            [RunIssueCode.EstimateUnavailable, RunIssueCode.StreamIdentityUnknown], false),

        // The plan names three streams for four chains. They block no study, but nothing can verify them after the runs.
        new("unverified-streams", Unverified, 9203, Replication, null, [], true, [RunIssueCode.StreamIdentityUnknown], false),
        new("copy", "original", 9203, Copied, null, [RunIssueCode.SuspectedReuse], false, [RunIssueCode.SuspectedReuse], false),
        new("recounted", "original", 9203, Recounted, null, [], true, [], true),

        // Without a grid there is no fingerprint of the cells, so nothing finds the copy. A note says so.
        new("unchecked-copy", "no-grid", 9203, Copied, null, [RunIssueCode.ReuseNotChecked], true, [RunIssueCode.ReuseNotChecked], true),

        // Both samplers ran, because the second analyst did not say that this study replicates another.
        new("unlinked", "original", 4101, Replication, null, [RunIssueCode.NotAReplication], false,
            [RunIssueCode.NotAReplication, RunIssueCode.StreamOverlap], false),
    ];

    [Fact]
    public void Original() => InFolder(SaveOriginals);

    [Fact]
    public void Replicate() => InFolder(folder =>
    {
        SaveEarlierSteps(folder, SaveOriginals);
        SaveReplications(folder);
    });

    [Fact]
    [Trait("Tier", "Slow")]
    public void Verify() => InFolder(folder =>
    {
        SaveEarlierSteps(folder, SaveOriginals, SaveReplications);

        // The same plan has the same bytes, whichever language wrote it.
        using var expected = new MemoryStream();
        Plan().Save(expected);
        Assert.Equal(expected.ToArray(), File.ReadAllBytes(Path.Combine(folder, "study.plan.json")));

        var other = LoadDraws(folder, "independent");
        foreach (var item in Cases)
        {
            var earlier = LoadRecord(folder, item.Earlier);
            var later = LoadRecord(folder, item.Name);
            CheckOutcomes(item, later);
            CheckWald(item, earlier, later);

            // A blocked method has no draws, but a file can be left from another run.
            var (a, b) = (LoadDraws(folder, item.Earlier), item.Block is null ? LoadDraws(folder, item.Name) : other);
            var comparison = BayesianComparison.Independent(earlier, a, later, b, Nuts, Effect);
            Assert.Equal(item.NutsIssues, comparison.Issues.Select(issue => issue.Code));
            Assert.Equal(earlier.Effect(Nuts, Effect), comparison.OriginalEffect);
            Assert.Equal(item.Block is null, comparison.ReplicationEffect is not null);
            Assert.Equal(item.HasNutsChange, comparison.Change is not null);
            if (comparison.Change is { } change)
            {
                CheckProduct(a["estimands"].Draws(), b["estimands"].Draws(), change);
            }

            // Another run of the same study has the same outcomes, and stops for the same reasons.
            var again = later.Plan.Bind(Data(item.Cells, "replication"), RunRequest.Replay(later));
            var (replay, draws) = item.Earlier == Unverified ? FitElsewhere(again, item.Cells) : Fit(again);
            CheckOutcomes(item, replay);
            Assert.Equal(later.Outcomes.Select(outcome => outcome.Reason), replay.Outcomes.Select(outcome => outcome.Reason));
            Assert.Equal(later.Outcomes.Select(outcome => outcome.Status == MethodStatus.Succeeded ? ReplayResult.Match : ReplayResult.Inconclusive),
                ReplayComparison.Compare(later, replay).Methods.Select(method => method.Result));
            Assert.Equal(item.Block is null ? b["estimands"].Draws() : null, draws?["estimands"].Draws());
        }

        // A copy of the first study is not the first study, even under its name.
        var original = LoadRecord(folder, "original");
        Assert.True(original.Plan.Check(Data(ReplicationStudy.Original, "original"), RunRequest.Replay(original)).IsValid);
        var refused = original.Plan.Check(Data(Copied, "original"), RunRequest.Replay(original));
        Assert.Equal(RunIssueCode.ReplayRowsChanged, Assert.Single(refused.Issues).Code);
    });

    private static void SaveOriginals(string folder)
    {
        using (var file = File.Create(Path.Combine(folder, "study.plan.json")))
        {
            Plan().Save(file);
        }

        var (record, draws) = Fit(Bind(Plan()));
        Save(folder, "original", record, draws);
        var (shorter, fewer) = Fit(Bind(Plan(chains: 2)));
        Save(folder, "two-chains", shorter, fewer);
        var (ungridded, same) = Fit(Bind(Plan(hasGrid: false)));
        Save(folder, "no-grid", ungridded, same);

        var (unnamed, second) = FitElsewhere(Bind(Plan(nuts => nuts.WithUnknownStreams())), ReplicationStudy.Original);
        Save(folder, "unknown", unnamed, second);
        var (unverified, third) = FitElsewhere(Bind(Plan(nuts => nuts.WithStreams(RandomStreamOperation.BayesianFit, 3))), ReplicationStudy.Original);
        Save(folder, Unverified, unverified, third);

        static BoundAnalysis Bind(AnalysisPlan plan) => plan.Bind(Data(ReplicationStudy.Original, "original"),
            plan.Sample!.GroupColumn is null ? RunRequest.Original(4101) : OriginalRequest);
    }

    private static void SaveReplications(string folder)
    {
        using var file = File.OpenRead(Path.Combine(folder, "study.plan.json"));
        var plan = AnalysisPlan.Load(file);
        foreach (var item in Cases)
        {
            var earlier = LoadRecord(folder, item.Earlier);
            var request = item.Name == "unlinked" ? RunRequest.Original(item.Seed) : RunRequest.Replicate(earlier, item.Seed, Evidence);
            if (item.Earlier == "two-chains")
            {
                request = request.WithPlanChange(PlanChangeKind.PlannedAmendment, "Two chains cannot show whether they agree.");
            }

            if (earlier.Request.ExpectedGrid is not null)
            {
                request = request.WithExpectedGrid(item.Cells[0].Trials == 20 ? ReplicationRequest.ExpectedGrid! : OriginalRequest.ExpectedGrid!);
            }

            var bound = (item.Earlier is "original" or "two-chains" ? plan : earlier.Plan).Bind(Data(item.Cells, "replication"), request);
            Assert.Equal(item.WaldIssues.Contains(RunIssueCode.SuspectedReuse), bound.Notes.Any(note => note.Code == RunIssueCode.SuspectedReuse));
            var (record, draws) = item.Earlier == Unverified ? FitElsewhere(bound, item.Cells) : Fit(bound);
            CheckOutcomes(item, record);
            CheckWald(item, earlier, record);
            Assert.Equal(item.Block is null, draws is not null);
            Save(folder, item.Name, record, draws);
        }
    }

    private static (RunRecord Record, Posterior? Draws) Fit(BoundAnalysis bound)
    {
        var token = TestContext.Current.CancellationToken;
        var run = bound.StartRun();
        run.Record(WaldLogit.Run(bound, Wald, token).Outcome);

        // A sampler that starts looks at this token first, and its outcome is then Canceled and not Blocked.
        var sampled = BayesianLogit.Run(bound, Nuts, cancellationToken: bound.IsBlocked(Nuts) ? new CancellationToken(canceled: true) : token);
        run.Record(sampled.Outcome);
        Assert.Equal(bound.IsBlocked(Nuts), sampled.Sampling is null);
        return (run.Finish(), sampled.Posterior);
    }

    /// <summary>Stands for another program that gets the same results. BayesianLogit does not run a plan with the wrong streams.</summary>
    private static (RunRecord Record, Posterior? Draws) FitElsewhere(BoundAnalysis bound, Cell[] cells)
    {
        var request = RunRequest.Original(bound.Request.Seed).WithExpectedGrid(bound.Request.ExpectedGrid!);
        var (record, draws) = Fit(Plan().Bind(Data(cells), request));
        var run = bound.StartRun();
        foreach (var outcome in record.Outcomes)
        {
            run.Record(MethodOutcome.Succeeded(bound, outcome.MethodId, [.. outcome.Effects], outcome.Details));
        }

        return (run.Finish(), draws);
    }

    private static void CheckOutcomes(Case item, RunRecord record)
    {
        Assert.Equal(item.Block is null ? RunStatus.Succeeded : RunStatus.Partial, record.Status);
        Assert.True(record.MethodSucceeded(Wald));
        if (item.Block is { } code)
        {
            var outcome = record.Outcomes.Single(outcome => outcome.MethodId == Nuts);
            Assert.Equal(MethodStatus.Blocked, outcome.Status);
            Assert.StartsWith($"{code}: ", outcome.Reason, StringComparison.Ordinal);
            Assert.Null(outcome.Streams);
        }
    }

    private static void CheckWald(Case item, RunRecord earlier, RunRecord later)
    {
        var comparison = FrequentistComparison.Independent(earlier, later, Wald, Effect);
        Assert.Equal(item.WaldIssues, comparison.Issues.Select(issue => issue.Code));
        Assert.Equal(earlier.Effect(Wald, Effect), comparison.OriginalEffect);
        Assert.Equal(later.Effect(Wald, Effect), comparison.ReplicationEffect);
        Assert.Equal(item.HasWaldChange, comparison.Change is not null);
        if (comparison.Change is { } change && item.Cells[0].Trials == 20)
        {
            // R gives the change, its standard error and its interval. See ReferenceValues/README.md.
            var expected = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "replication.csv"))
                .Select(line => line.Split(',')).Single(cells => cells[0] == "wald-change")
                .Skip(1).Select(cell => double.Parse(cell, CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal(expected[0], change.Estimate, 1e-7);
            Assert.Equal(expected[2], change.Lower, 1e-7);
            Assert.Equal(expected[3], change.Upper, 1e-7);
        }
    }

    // Every pair of draws counts, whatever their positions. Sort them all, which the library does not do.
    private static void CheckProduct(double[] first, double[] second, ReportedEffect change)
    {
        var pairs = (from y in second from x in first select y - x).Order().ToArray();
        Assert.Equal(pairs.Average(), change.Estimate, 1e-12);
        Assert.Equal(Stats.Quantile<double>(pairs, 0.025), change.Lower, 1e-12);
        Assert.Equal(Stats.Quantile<double>(pairs, 0.975), change.Upper, 1e-12);
        Assert.True(change.Details.TryGetNumber("probabilityPositive", out var positive));
        Assert.Equal(pairs.Count(value => value > 0) / (double)pairs.Length, positive, 1e-12);
    }

    /// <summary>The plan of the example with few draws, and limits that they pass.</summary>
    private static AnalysisPlan Plan(Func<MethodSpec, MethodSpec>? change = null, int chains = 4, bool hasGrid = true)
    {
        var rows = SampleRule.RequireComplete("cell");
        var recipe = new NutsRecipe { Chains = chains, Warmup = 100, Draws = 60, Checks = new SamplingCheckOptions(3, 0, 0, 1000, 1000) };
        var nuts = BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, 1), recipe, 0.95, Effect);
        return AnalysisPlan.Create("task-success", ReplicationStudy.Formula(Center.At(10)))
            .WithUnit("age", "year")
            .WithSample(hasGrid ? rows.RequireBinomialGrid("group", "age", "trials") : rows)
            .WithEstimand(Estimand.LogOddsRatio(Effect, At(12, "B"), At(12, "A")))
            .WithMethod(WaldLogit.Plan(Wald, new CountFitOptions { MaxIterations = 50, Tolerance = 1e-9 }, 0.95, Effect))
            .WithMethod(change?.Invoke(nuts) ?? nuts);
    }

    private static void Save(string folder, string name, RunRecord record, Posterior? draws)
    {
        using (var file = File.Create(Path.Combine(folder, name + ".run")))
        {
            record.Save(file);
        }

        if (draws is not null)
        {
            using var file = File.Create(Path.Combine(folder, name + ".posterior"));
            draws.Save(file);
        }
    }

    private static RunRecord LoadRecord(string folder, string name)
    {
        using var file = File.OpenRead(Path.Combine(folder, name + ".run"));
        return RunRecord.Load(file);
    }

    private static Posterior LoadDraws(string folder, string name)
    {
        using var file = File.OpenRead(Path.Combine(folder, name + ".posterior"));
        return ParameterDraws.Load<Posterior>(file);
    }

    /// <summary>Does the steps that another process does if the tests share a folder.</summary>
    private static void SaveEarlierSteps(string folder, params ReadOnlySpan<Action<string>> steps)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is null)
        {
            foreach (var step in steps)
            {
                step(folder);
            }
        }
    }

    private static void InFolder(Action<string> test)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { } shared)
        {
            test(shared);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-replication-");
        try
        {
            test(folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
