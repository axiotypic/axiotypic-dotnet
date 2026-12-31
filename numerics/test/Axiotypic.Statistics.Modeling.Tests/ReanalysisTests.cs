// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.Plans.RunIssueCode;
using static Axiotypic.Statistics.Modeling.ReplicateTests;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;
using static Axiotypic.Statistics.Modeling.RunRecordTests;

namespace Axiotypic.Statistics.Modeling;

public sealed class ReanalysisTests
{
    private const string Reason = "A wider prior";

    [Fact]
    public void AReanalysisRefersToTheEarlierRecord()
    {
        // With the same seed, the methods share random numbers. The two runs share their data too, so this blocks nothing.
        var original = OriginalRun();
        var request = Reanalyze(original, 4101);
        var earlier = request.Reanalyzed!;
        Assert.Same(original.Plan, earlier.Plan);
        Assert.Equal(("original", "v1", 4101UL, AnalysisKind.Planned, Reason),
            (earlier.StudyId, earlier.Revision, earlier.Seed, earlier.Kind, earlier.Reason));
        Assert.Equal((original.ComputeFingerprint(), OriginalRows), (earlier.RunFingerprint, earlier.RowFingerprint));
        Assert.Equal((false, null), (request.IsReplay, request.Parent));

        Assert.Empty(ChangedPlan().Check(Data(Original, "original"), request).Issues);
        var bound = ChangedPlan().Bind(Data(Original, "original"), request);
        Assert.False(bound.IsBlocked(Nuts));
        Assert.Same(earlier, Finish(bound).Request.Reanalyzed);

        // The other kinds of run refer to no such record.
        Assert.Null(original.Request.Reanalyzed);
        Assert.Null(RunRequest.Replay(original).Reanalyzed);
        Assert.Null(Replicate(original, 9203).Reanalyzed);
    }

    [Fact]
    public void AReplayOfAReanalysisHasTheSameChoicesOnlyWithTheSameLink()
    {
        var original = OriginalRun();
        var request = Link(original);
        using var file = new MemoryStream();
        Finish(ChangedPlan().Bind(Data(Original, "original"), request)).Save(file);
        file.Position = 0;
        Assert.True(request.HasSameChoices(RunRequest.Replay(RunRecord.Load(file))));

        var bound = Plan().Bind(Data(Original, "original"), OriginalRequest);
        var another = Finish(bound, MethodOutcome.Canceled(bound, Nuts));
        foreach (var other in new[]
        {
            RunRequest.Original(4102).WithExpectedGrid(OriginalRequest.ExpectedGrid!), Link(another), Link(original, AnalysisKind.Planned), Link(original, reason: "x"),
        })
        {
            Assert.False(request.HasSameChoices(other));
            Assert.False(other.HasSameChoices(request));
        }

        static RunRequest Link(RunRecord earlier, AnalysisKind kind = AnalysisKind.Exploratory, string reason = Reason) =>
            RunRequest.Reanalyze(earlier, 4102, kind, reason).WithExpectedGrid(OriginalRequest.ExpectedGrid!);
    }

    [Fact]
    public void AFailedFitAndALaterAttemptEachKeepTheirReason()
    {
        var original = OriginalRun();
        var second = ChangedPlan().Bind(Data(Original, "original"), Reanalyze(original, 4102));
        var failed = Finish(second, MethodOutcome.Failed(second, Nuts, "No start had a finite density."));
        var third = Plan().Bind(Data(Original, "original"),
            RunRequest.Reanalyze(failed, 4103, AnalysisKind.Exploratory, "The wider prior gave no draws").WithExpectedGrid(OriginalRequest.ExpectedGrid!));
        var last = Finish(third, MethodOutcome.Succeeded(third, Nuts, [NutsEffect()]));

        // Each record names the one before it, so the three form a chain back to the first.
        Assert.Equal((failed.ComputeFingerprint(), AnalysisKind.Exploratory), (last.Request.Reanalyzed!.RunFingerprint, last.Request.Reanalyzed.Kind));
        Assert.Equal((original.ComputeFingerprint(), AnalysisKind.Planned), (failed.Request.Reanalyzed!.RunFingerprint, failed.Request.Reanalyzed.Kind));
        Assert.Equal("No start had a finite density.", failed.Outcomes[1].Reason);

        // A record that was changed after the link no longer fits it.
        var changed = Finish(second, MethodOutcome.Canceled(second, Nuts));
        Assert.NotEqual(changed.ComputeFingerprint(), last.Request.Reanalyzed.RunFingerprint);
    }

    [Fact]
    public void TheFingerprintOfARecordIsTheHashOfItsFile()
    {
        // The program sha256sum gives this for the file.
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "original.v1.run"));
        var record = RunRecord.Load(new MemoryStream(bytes));
        Assert.Equal("run-v1:b2d7159081bbc6cdac7fec7640c0268487d401d1458c2d562964e00a629eab42", record.ComputeFingerprint());
        Assert.Equal($"run-v1:{Convert.ToHexStringLower(SHA256.HashData(bytes))}", record.ComputeFingerprint());

        // One digit of an estimate, or another system, is enough for another hash.
        var bound = Plan().Bind(Data(Original), OriginalRequest);
        var system = new RunEnvironment("0.25.0", ".NET 11.0.1", "Ubuntu 24.04.5 LTS", "x64", 256);
        var first = Finish(bound, system, []).ComputeFingerprint();
        Assert.Equal(first, Finish(bound, system, []).ComputeFingerprint());
        Assert.NotEqual(first, Finish(bound, new RunEnvironment("0.25.0", ".NET 11.0.2", "Ubuntu 24.04.5 LTS", "x64", 256), []).ComputeFingerprint());
        Assert.NotEqual(first, Finish(bound, system, [MethodOutcome.Succeeded(bound, Wald, [WaldEffect()])]).ComputeFingerprint());
    }

    [Fact]
    public void OtherRowsAreRefused()
    {
        var request = Reanalyze(OriginalRun(), 4102);
        var recount = Original;
        recount[4] = recount[4] with { Successes = 6 };
        var renamed = Original;
        renamed[4] = renamed[4] with { Id = "x" };
        foreach (var cells in new[] { recount, renamed, [.. Original.Reverse()] })
        {
            var issue = Assert.Single(ChangedPlan().Check(Data(cells, "original"), request).Issues);
            Assert.Equal((ReanalysisRowsChanged, IssueScope.Plan, true), (issue.Code, issue.Scope, issue.IsBlocking));
            Assert.StartsWith("The rows are not those of the earlier run with the plan 'task-success-v1'.", issue.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void APlanWithOtherColumnsStillNeedsTheRowsOfTheEarlierRun()
    {
        // The new plan leaves out the age. The check compares it all the same, because the earlier plan used it.
        var plan = GroupsOnly();
        var request = RunRequest.Reanalyze(OriginalRun(), 1, AnalysisKind.Exploratory, "The slopes were unclear");
        Assert.Empty(plan.Check(Data(Original, "original"), request).Issues);
        var record = Finish(plan.Bind(Data(Original, "original"), request));
        Assert.Equal(OriginalRows, record.Request.Reanalyzed!.RowFingerprint);
        Assert.NotEqual(OriginalRows, record.RowFingerprint);

        var other = Original;
        other[4] = other[4] with { Age = 11 };
        Assert.Equal([ReanalysisRowsChanged], Codes(plan.Check(Data(other, "original"), request)));

        // A missing number is not a value of the earlier run. Without the column, or with text in it, nobody can tell.
        var missing = Frame(Original);
        missing[1] = Series.Create(new double[] { 8, double.NaN, 12, 8, 10, 12, 8, 10, 12 }, name: "age");
        Assert.StartsWith("The rows are not those", Assert.Single(plan.Check(StudyData.FromFrame("original", "v1", missing), request).Issues).Message,
            StringComparison.Ordinal);
        var none = Frame(Original);
        Assert.True(none.Remove(none["age"]!));
        var words = Frame(Original);
        words[1] = Series.Create(["8", "10", "12", "8", "10", "12", "8", "10", "12"], name: "age");
        foreach (var frame in new[] { none, words })
        {
            var issue = Assert.Single(plan.Check(StudyData.FromFrame("original", "v1", frame), request).Issues);
            Assert.Equal(ReanalysisRowsChanged, issue.Code);
            Assert.StartsWith("A column that the earlier plan 'task-success-v1' used is missing", issue.Message, StringComparison.Ordinal);
        }

        // The same holds for a label that is missing.
        var ages = AnalysisPlan.Create("ages-only", Modeling.Formula.Binomial("successes", "trials")
                .On(Modeling.Formula.Intercept + Modeling.Formula.Continuous<double>("age", Center.At(10)))).WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio(Effect, Profile.Empty.With("age", 12d), Profile.Empty.With("age", 10d)))
            .WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
        var gap = Frame(Original);
        gap[2] = Series.Create(["A", "A", null!, "B", "B", "B", "C", "C", "C"], name: "group");
        Assert.Empty(ages.Check(Data(Original, "original"), request).Issues);
        Assert.StartsWith("A column that the earlier plan 'task-success-v1' used is missing",
            Assert.Single(ages.Check(StudyData.FromFrame("original", "v1", gap).WithUnit("age", "year"), request).Issues).Message, StringComparison.Ordinal);

        // The other way round, a new plan can use a column that the earlier one did not.
        var first = Finish(plan.Bind(Data(Original, "original"), RunRequest.Original(1)));
        Assert.Empty(Plan().Check(Data(Original, "original"), Reanalyze(first, 1)).Issues);
        Assert.Equal([ReanalysisRowsChanged], Codes(Plan().Check(Data(CopyOf(Original), "original"), Reanalyze(first, 1))));
    }

    [Fact]
    public void AColumnThatAPlanLeftOutIsStillCheckedLater()
    {
        // The second plan leaves out the age, and the third one has it again. The last one leaves it out once more.
        var data = Data(Original, "original");
        var first = OriginalRun();
        var second = SaveAndLoad(Finish(GroupsOnly().Bind(data, RunRequest.Reanalyze(first, 1, AnalysisKind.Exploratory, "r"))));
        var third = SaveAndLoad(Finish(Plan().Bind(data, Reanalyze(second, 4102))));
        var fourth = SaveAndLoad(Finish(GroupsOnly().Bind(data, RunRequest.Reanalyze(third, 2, AnalysisKind.Exploratory, "r"))));
        Assert.Empty(first.Request.Reanalyzed?.OlderRows ?? []);
        Assert.Empty(second.Request.Reanalyzed!.OlderRows);
        Assert.Equal((first.Plan.Id, OriginalRows), Rows(Assert.Single(third.Request.Reanalyzed!.OlderRows)));
        Assert.Equal((second.Plan.Id, second.RowFingerprint), Rows(Assert.Single(fourth.Request.Reanalyzed!.OlderRows)));
        Assert.Equal(("task-success-v1", OriginalRows), Rows(Assert.Single(Reanalyze(fourth, 4103).Reanalyzed!.OlderRows)));

        // Two rows of a group swap their ages, which leaves the grid as it was.
        var swapped = Original;
        (swapped[0], swapped[2]) = (swapped[0] with { Age = 12 }, swapped[2] with { Age = 8 });
        foreach (var (plan, request) in new[] { (Plan(), Reanalyze(first, 4104)), (Plan(), Reanalyze(second, 4104)), (Plan(), Reanalyze(fourth, 4104)),
            (GroupsOnly(), RunRequest.Reanalyze(second, 3, AnalysisKind.Exploratory, "r")) })
        {
            Assert.Empty(plan.Check(data, request).Issues);
            var issue = Assert.Single(plan.Check(Data(swapped, "original"), request).Issues);
            Assert.Equal(ReanalysisRowsChanged, issue.Code);
            Assert.StartsWith("The rows are not those of the earlier run with the plan 'task-success-v1'.", issue.Message, StringComparison.Ordinal);
        }

        static (string, string) Rows(PlanRows rows) => (rows.Plan.Id, rows.Fingerprint);
    }

    [Fact]
    public void AnotherKeyColumnNeedsTheSameKeys()
    {
        var request = RunRequest.Reanalyze(OriginalRun(), 1, AnalysisKind.Exploratory, "r");
        var plan = GroupsOnly("otherKey");
        Assert.Empty(plan.Check(WithKeys([.. Original.Select(cell => cell.Id)]), request).Issues);
        var issue = Assert.Single(plan.Check(WithKeys([.. Original.Select(cell => cell.Id).Reverse()]), request).Issues);
        Assert.Equal(ReanalysisRowsChanged, issue.Code);
        Assert.StartsWith("The row keys in 'otherKey' are not those that the earlier run with the plan 'task-success-v1' took from 'cell'.", issue.Message,
            StringComparison.Ordinal);

        static StudyData WithKeys(string[] keys)
        {
            var frame = Frame(Original);
            frame.Add(Series.Create(keys, name: "otherKey"));
            return StudyData.FromFrame("original", "v1", frame);
        }
    }

    [Fact]
    public void AnotherStudyOrVersionIsRefused()
    {
        var request = Reanalyze(OriginalRun(), 4102);
        var issue = Assert.Single(ChangedPlan().Check(Data(Original, "copy"), request).Issues);
        Assert.Equal((ReanalysisStudyChanged, IssueScope.Plan, true), (issue.Code, issue.Scope, issue.IsBlocking));
        Assert.StartsWith("A reanalysis needs version 'v1' of the study 'original', and this is version 'v1' of 'copy'.", issue.Message, StringComparison.Ordinal);
        var later = StudyData.FromFrame("original", "v2", Frame(Original)).WithUnit("age", "year");
        Assert.Equal([ReanalysisStudyChanged], Codes(ChangedPlan().Check(later, request)));
    }

    [Fact]
    public void TheSamePlanNeedsAnotherSeed()
    {
        var original = OriginalRun();
        var issue = Assert.Single(Plan().Check(Data(Original, "original"), Reanalyze(original, 4101)).Issues);
        Assert.Equal((ReanalysisUnchanged, IssueScope.Plan, true), (issue.Code, issue.Scope, issue.IsBlocking));
        Assert.Contains("RunRequest.Replay", issue.Message, StringComparison.Ordinal);
        Assert.Empty(Plan().Check(Data(Original, "original"), Reanalyze(original, 4102)).Issues);
    }

    [Fact]
    public void ARequestNeedsAReasonAndAKnownKind()
    {
        var original = OriginalRun();
        Assert.Throws<ArgumentNullException>("earlier", () => RunRequest.Reanalyze(null!, 1, AnalysisKind.Planned, Reason));
        Assert.Throws<ArgumentException>("reason", () => RunRequest.Reanalyze(original, 1, AnalysisKind.Planned, " "));
        Assert.Throws<ArgumentException>("reason", () => RunRequest.Reanalyze(original, 1, AnalysisKind.Planned, "\ud800"));
        Assert.Throws<ArgumentOutOfRangeException>("kind", () => RunRequest.Reanalyze(original, 1, (AnalysisKind)2, Reason));
        Assert.Contains("RunRequest.Reanalyze", Assert.Throws<InvalidOperationException>(() =>
            Reanalyze(original, 1).WithPlanChange(PlanChangeKind.PlannedAmendment, "r")).Message, StringComparison.Ordinal);

        // A terminal would act on a control character.
        Assert.Equal("a\\u001Bb", RunRequest.Reanalyze(original, 1, AnalysisKind.Planned, "a\u001bb").Reanalyzed!.Reason);
    }

    [Fact]
    public void AReplayOfAReanalysisKeepsTheEarlierRun()
    {
        var record = Finish(GroupsOnly().Bind(Data(Original, "original"), RunRequest.Reanalyze(OriginalRun(), 1, AnalysisKind.Exploratory, Reason)));
        var request = RunRequest.Replay(record);
        Assert.Same(record.Request.Reanalyzed, request.Reanalyzed);

        // The replay repeats this run and not the earlier one, so it needs only the columns of this plan.
        var frame = Frame(Original);
        Assert.True(frame.Remove(frame["age"]!));
        var replay = Finish(GroupsOnly().Bind(StudyData.FromFrame("original", "v1", frame), request));
        Assert.Equal((true, record.RowFingerprint), (replay.Request.IsReplay, replay.RowFingerprint));
    }

    [Fact]
    public void AReanalysisIsNotAnIndependentStudy()
    {
        var original = OriginalRun();
        var record = Finish(ChangedPlan().Bind(Data(Original, "original"), Reanalyze(original, 4102)));
        var issue = StudyPair.Check(original, record, Wald, Effect).Issues[0];
        Assert.Equal((NotAReplication, true), (issue.Code, issue.IsBlocking));
        Assert.Contains("the same data", issue.Message, StringComparison.Ordinal);

        // The record of a replication names the first study. A reanalysis of it names only that record.
        var replication = Finish(Plan().Bind(Data(Replication), Replicate(original, 9203)));
        var again = Finish(ChangedPlan().Bind(Data(Replication),
            RunRequest.Reanalyze(replication, 9204, AnalysisKind.Planned, Reason).WithExpectedGrid(replication.Request.ExpectedGrid!)));
        Assert.Null(again.Request.Parent);
        issue = StudyPair.Check(original, again, Wald, Effect).Issues[0];
        Assert.Equal(NotAReplication, issue.Code);
        Assert.Contains("does not say that it is independent of 'original'", issue.Message, StringComparison.Ordinal);

        // Another study can still replicate a reanalysis.
        Assert.Empty(ChangedPlan().Check(Data(Replication), Replicate(record, 9203)).Issues);
    }

    [Fact]
    public void TheTextSaysWhatChangedAndWhy()
    {
        var original = OriginalRun();
        var text = Finish(ChangedPlan().Bind(Data(Original, "original"), Reanalyze(original, 4102))).ToString();
        Assert.Contains("The earlier run had the plan 'task-success-v1' and the seed 4101.", text, StringComparison.Ordinal);
        Assert.Contains("planned this analysis before anyone saw an outcome", text, StringComparison.Ordinal);
        Assert.Contains("Reason: A wider prior", text, StringComparison.Ordinal);
        Assert.Contains("settings.priorStandardDeviation: changed from 1 to 2.", text.ReplaceLineEndings(" "), StringComparison.Ordinal);
        Assert.DoesNotContain("run-v1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("again", original.ToString(), StringComparison.Ordinal);

        var request = RunRequest.Reanalyze(original, 4102, AnalysisKind.Exploratory, "Another seed").WithExpectedGrid(OriginalRequest.ExpectedGrid!);
        text = Finish(Plan().Bind(Data(Original, "original"), request)).ToString();
        Assert.Contains("This analysis is exploratory.", text, StringComparison.Ordinal);
        Assert.Contains("Both runs have the same plan.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AReportOfAReanalysisIsRefused()
    {
        var record = Finish(ChangedPlan().Bind(Data(Original, "original"), Reanalyze(OriginalRun(), 4102)));
        var disclosure = Disclosure.Create(AnalysisKind.Planned, "commit 4f2a", "Ask the data committee.");
        Assert.Throws<NotSupportedException>(() => PublicReport.Create(record, disclosure));
    }

    internal static RunRequest Reanalyze(RunRecord earlier, ulong seed) =>
        RunRequest.Reanalyze(earlier, seed, AnalysisKind.Planned, Reason).WithExpectedGrid(OriginalRequest.ExpectedGrid!);

    /// <summary>A plan for the same study that compares the groups without the age.</summary>
    internal static AnalysisPlan GroupsOnly(string key = "cell") => AnalysisPlan.Create("groups-only", Modeling.Formula.Binomial("successes", "trials")
            .On(Modeling.Formula.Intercept + Modeling.Formula.Categorical<string>("group", Coding.Treatment("A"), ["A", "B", "C"])))
        .WithSample(SampleRule.RequireComplete(key))
        .WithEstimand(Estimand.LogOddsRatio(Effect, Profile.Empty.With("group", "B"), Profile.Empty.With("group", "A")))
        .WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));

    private static RunRecord SaveAndLoad(RunRecord record)
    {
        using var stream = new MemoryStream();
        record.Save(stream);
        stream.Position = 0;
        return RunRecord.Load(stream);
    }

    private static Cell[] CopyOf(Cell[] cells) => [.. cells.Select(cell => cell with { Id = $"x{cell.Id}" })];

    private static IEnumerable<RunIssueCode> Codes(PlanCheck check) => check.Issues.Select(issue => issue.Code);
}
