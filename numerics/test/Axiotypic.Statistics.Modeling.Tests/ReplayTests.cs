// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.Plans.RunIssueCode;
using static Axiotypic.Statistics.Modeling.ReplicateTests;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;
using static Axiotypic.Statistics.Modeling.RunRecordTests;

namespace Axiotypic.Statistics.Modeling;

public sealed class ReplayTests
{
    [Fact]
    public void AReplayHasTheChoicesOfItsRecord()
    {
        var original = OriginalRun();
        var request = RunRequest.Replay(original);
        Assert.Equal((4101UL, true), (request.Seed, request.IsReplay));
        Assert.Same(original.Request.ExpectedGrid, request.ExpectedGrid);
        Assert.Null(request.Parent);
        Assert.False(original.Request.IsReplay);

        // The same random numbers are what a replay needs, so they block nothing.
        Assert.Empty(Plan().Check(Data(Original, "original"), request).Issues);
        var bound = original.Plan.Bind(Data(Original, "original"), request);
        Assert.False(bound.IsBlocked(Nuts));
        var record = Finish(bound, MethodOutcome.Canceled(bound, Nuts));
        Assert.True(record.Request.IsReplay);
        Assert.Equal((original.RowFingerprint, original.Outcomes[1].Streams), (record.RowFingerprint, record.Outcomes[1].Streams));
    }

    [Fact]
    public void OtherRowsAreRefused()
    {
        var request = RunRequest.Replay(OriginalRun());
        var recount = Original;
        recount[4] = recount[4] with { Successes = 6 };
        var renamed = Original;
        renamed[4] = renamed[4] with { Id = "x" };

        // These two rows have the same counts, so only their keys show that they were swapped.
        var swapped = Original;
        Assert.Equal((swapped[1].Successes, swapped[1].Trials), (swapped[3].Successes, swapped[3].Trials));
        (swapped[1], swapped[3]) = (swapped[1] with { Id = swapped[3].Id }, swapped[3] with { Id = swapped[1].Id });
        foreach (var (cells, hint) in new[]
        {
            (swapped, "with other row keys"),
            (recount, "The rows are not those"), (renamed, "with other row keys"), ([.. Original.Reverse()], "with other row keys"),
        })
        {
            var issue = Assert.Single(Plan().Check(Data(cells, "original"), request).Issues);
            Assert.Equal((ReplayRowsChanged, IssueScope.Plan, true), (issue.Code, issue.Scope, issue.IsBlocking));
            Assert.Contains(hint, issue.Message, StringComparison.Ordinal);
            Assert.Contains("ReplayRowsChanged", Assert.Throws<InvalidOperationException>(() => Plan().Bind(Data(cells, "original"), request)).Message,
                StringComparison.Ordinal);
        }

        // The grid of the record finds a missing row, and an extra one, before the rows are compared.
        Assert.Equal([MissingCell], Codes(Plan().Check(Data(Original[1..], "original"), request)));
        Assert.Equal([DuplicateCell], Codes(Plan().Check(Data([.. Original, Original[0] with { Id = "x" }], "original"), request)));
    }

    [Fact]
    public void ChangedRowsAreNamedBeforeTheirEffectOnTheDesign()
    {
        // With one age, the rows no longer determine the estimand. The cause is that they are not the rows of the record.
        var plan = WithoutAGrid();
        var original = Finish(plan.Bind(Data(Original), RunRequest.Original(1)));
        var data = Data([.. Original.Select(cell => cell with { Age = 10 })]);
        Assert.Contains(EstimandUnsupported, Codes(plan.Check(data, RunRequest.Original(1))));
        Assert.Equal([ReplayRowsChanged], Codes(plan.Check(data, RunRequest.Replay(original))));
        Assert.Empty(plan.Check(Data(Original), RunRequest.Replay(original)).Issues);

        // Without a grid, the rows are all that there is to compare.
        Assert.Equal([ReplayRowsChanged], Codes(plan.Check(Data(Original[1..]), RunRequest.Replay(original))));
    }

    [Fact]
    public void AnotherStudyOrVersionIsRefused()
    {
        var request = RunRequest.Replay(OriginalRun());
        Assert.Equal([ReplayStudyChanged], Codes(Plan().Check(Data(Original), request)));
        var later = StudyData.FromFrame("original", "v2", Frame(Original)).WithUnit("age", "year");
        var issue = Assert.Single(Plan().Check(later, request).Issues);
        Assert.Equal("A replay needs version 'v1' of the study 'original', and this is version 'v2' of 'original'.", issue.Message);
    }

    [Fact]
    public void AnotherPlanIsRefused()
    {
        var issue = Assert.Single(ChangedPlan().Check(Data(Original, "original"), RunRequest.Replay(OriginalRun())).Issues);
        Assert.Equal((ReplayPlanChanged, IssueScope.Plan, true), (issue.Code, issue.Scope, issue.IsBlocking));
        Assert.EndsWith("method 'nuts', settings.priorStandardDeviation: changed from 1 to 2.", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReplayTakesNoOtherChoices()
    {
        var request = RunRequest.Replay(OriginalRun());
        Assert.Throws<InvalidOperationException>(() => request.WithExpectedGrid(OriginalRequest.ExpectedGrid!));
        Assert.Throws<InvalidOperationException>(() => request.WithPlanChange(PlanChangeKind.PlannedAmendment, "r"));
        Assert.Throws<ArgumentNullException>("record", () => RunRequest.Replay(null!));

        // A replication has an earlier plan, and its replay still takes no change.
        var replication = Finish(Plan().Bind(Data(Replication), Replicate(OriginalRun(), 9203)));
        Assert.Throws<InvalidOperationException>(() => RunRequest.Replay(replication).WithPlanChange(PlanChangeKind.PlannedAmendment, "r"));
    }

    [Fact]
    public void TheReplayOfAReplicationKeepsTheEarlierStudyAndItsNotes()
    {
        // The seed of the first study blocks one method, and it must stay blocked.
        var bound = Plan().Bind(Data(Replication), Replicate(OriginalRun(), 4101));
        var replication = Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()]));
        var request = RunRequest.Replay(replication);
        Assert.Same(replication.Request.Parent, request.Parent);
        var again = replication.Plan.Bind(Data(Replication), request);
        Assert.Equal(replication.Notes.Select(note => note.ToString()), again.Notes.Select(note => note.ToString()));
        Assert.True(again.IsBlocked(Nuts));

        // A replay can be repeated too, and a new study can replicate it.
        var second = Finish(again, MethodOutcome.Succeeded(again, Wald, [WaldEffect()]));
        Assert.True(again.Plan.Check(Data(Replication), RunRequest.Replay(second)).IsValid);
        var next = RunRequest.Replicate(second, 1, "Other schools");
        Assert.Equal((false, "study"), (next.IsReplay, next.Parent!.StudyId));
    }

    [Fact]
    public void TwoRequestsHaveTheSameChoicesOnlyIfEachOneIsEqual()
    {
        var change = new PlanChange(PlanChangeKind.PlannedAmendment, "A wider\nprior");
        var request = Request();
        var record = Finish(ChangedPlan().Bind(Data(Replication), request));
        using var file = new MemoryStream();
        record.Save(file);
        file.Position = 0;

        // Each of these has other objects with the same values.
        Assert.True(request.HasSameChoices(Request()));
        Assert.True(request.HasSameChoices(RunRequest.Replay(RunRecord.Load(file))));
        Assert.True(OriginalRequest.HasSameChoices(RunRequest.Replay(OriginalRun())));
        Assert.True(RunRequest.Original(1).HasSameChoices(RunRequest.Original(1)));

        foreach (var other in new[]
        {
            Request(seed: 1), RunRequest.Create(9203, Parent()), Request(grid: Grid(["A", "B", "D"])), Request(grid: Grid(ages: [10, 12, 15])), Request(grid: Grid(trials: 21)),
            RunRequest.Original(9203).WithExpectedGrid(Grid()), Request(Parent(study: "x")), Request(Parent(revision: "x")), Request(Parent(seed: 1)),
            Request(Parent(rows: "x")), Request(Parent(cells: "x")), Request(Parent(hasCells: false)), Request(Parent(started: 1)), Request(Parent(evidence: "x")),
            Request(Parent(plan: UnknownPlan())), Request(Parent(hasChange: false)), Request(Parent(reason: "x")), Request(Parent(kind: PlanChangeKind.ExploratoryAnalysis)),
        })
        {
            Assert.False(request.HasSameChoices(other));
            Assert.False(other.HasSameChoices(request));
        }

        RunRequest Request(ParentRun? parent = null, ulong seed = 9203, BinomialGrid? grid = null) =>
            RunRequest.Create(seed, parent ?? Parent()).WithExpectedGrid(grid ?? Grid());

        static BinomialGrid Grid(string[]? groups = null, double[]? ages = null, int trials = 20) =>
            BinomialGrid.Create(groups ?? ["A", "B", "C"], ages ?? [10, 12, 14], trials);

        ParentRun Parent(AnalysisPlan? plan = null, string study = "original", string revision = "v1", ulong seed = 4101, string? rows = null, string? cells = null,
            bool hasCells = true, int started = 2, string evidence = "Other schools", bool hasChange = true, string? reason = null, PlanChangeKind? kind = null)
        {
            var original = OriginalRun(plan);
            return new(original.Plan, study, revision, seed, rows ?? original.RowFingerprint, hasCells ? cells ?? original.ObservedCellFingerprint : null,
                [.. original.Plan.Methods.Take(started)], evidence, hasChange ? new(kind ?? change.Kind, reason ?? change.Reason) : null);
        }
    }

    internal static AnalysisPlan WithoutAGrid() => AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell")).WithEstimand(Plan().Estimands[0]).WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));

    private static IEnumerable<RunIssueCode> Codes(PlanCheck check) => check.Issues.Select(issue => issue.Code);
}
