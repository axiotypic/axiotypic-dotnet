// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using static Axiotypic.Modeling.ReplicationStudy;
using static Axiotypic.Modeling.RunIssueCode;
using static Axiotypic.Modeling.RunRecordTests;

namespace Axiotypic.Modeling;

public sealed class ReplicateTests
{
    private const string Evidence = "Other schools and other pupils";

    [Fact]
    public void AnIndependentStudyHasNoIssue()
    {
        var original = OriginalRun();
        var request = Replicate(original, 9203);
        var parent = request.Parent!;
        Assert.Equal(("original", "v1", 4101UL, Evidence), (parent.StudyId, parent.Revision, parent.Seed, parent.Evidence));
        Assert.Equal((OriginalRows, OriginalCells), (parent.RowFingerprint, parent.ObservedCellFingerprint));
        Assert.Equal([new PhiloxStreamRange(4101, RandomStreamOperation.BayesianFit, 4)], parent.Streams);

        Assert.Empty(Plan().Check(Data(Replication), request).Issues);
        var bound = Plan().Bind(Data(Replication), request);
        Assert.False(bound.IsBlocked(Wald));
        Assert.False(bound.IsBlocked(Nuts));
        Assert.Same(parent, Finish(bound).Request.Parent);

        // A first analysis has no earlier run.
        Assert.Null(original.Request.Parent);
    }

    [Fact]
    public void TheSameSeedBlocksOnlyTheMethodThatDrawsRandomNumbers()
    {
        var request = Replicate(OriginalRun(), 4101);
        var check = Plan().Check(Data(Replication), request);
        var issue = Assert.Single(check.Issues);
        Assert.Equal((StreamOverlap, IssueScope.Method, true, Nuts), (issue.Code, issue.Scope, issue.IsBlocking, issue.MethodId));
        Assert.True(check.IsValid);
        check.ThrowIfInvalid();

        var bound = Plan().Bind(Data(Replication), request);
        Assert.True(bound.IsBlocked(Nuts));
        Assert.False(bound.IsBlocked(Wald));
        Assert.Throws<ArgumentException>("methodId", () => bound.IsBlocked("x"));

        // It must not run, so it cannot have done anything.
        Assert.Throws<ArgumentException>("methodId", () => MethodOutcome.Succeeded(bound, Nuts, [NutsEffect()]));
        Assert.Throws<ArgumentException>("methodId", () => MethodOutcome.Failed(bound, Nuts, "r"));
        Assert.Throws<ArgumentException>("methodId", () => MethodOutcome.Canceled(bound, Nuts));
        var record = Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()]), MethodOutcome.Blocked(bound, Nuts, issue.Message));
        Assert.Equal((RunStatus.Partial, StreamOverlap), (record.Status, Assert.Single(record.Notes).Code));
        Assert.Null(record.Outcomes[1].Streams);
    }

    [Fact]
    public void AMethodThatNeverStartedDrewNothing()
    {
        var bound = Plan().Bind(Data(Original, "original"), OriginalRequest);
        foreach (var original in new[] { Finish(bound), Finish(bound, MethodOutcome.Blocked(bound, Nuts, "r")) })
        {
            Assert.Empty(Replicate(original, 4101).Parent!.Streams);
            Assert.Empty(Plan().Check(Data(Replication), Replicate(original, 4101)).Issues);
        }

        // One that failed or was stopped can have drawn some.
        foreach (var original in new[] { Finish(bound, MethodOutcome.Failed(bound, Nuts, "r")), Finish(bound, MethodOutcome.Canceled(bound, Nuts)) })
        {
            Assert.Equal([StreamOverlap], Codes(Plan().Check(Data(Replication), Replicate(original, 4101))));
        }
    }

    [Fact]
    public void AnotherMethodCanDrawTheSameNumbers()
    {
        // The second method shares some of the streams of the first. The third has another operation.
        var plan = Plan()
            .WithMethod(MethodSpec.Create("two chains", "k", 1, Effect).WithStreams(RandomStreamOperation.BayesianFit, 2))
            .WithMethod(MethodSpec.Create("bootstrap", "k", 1, Effect).WithStreams(RandomStreamOperation.RegressionParametricBootstrap, 100));
        var bound = plan.Bind(Data(Original, "original"), OriginalRequest);
        var original = Finish(bound, MethodOutcome.Failed(bound, "two chains", "r"));
        var issues = plan.Check(Data(Replication), Replicate(original, 4101)).Issues;
        Assert.Equal([(StreamOverlap, Nuts), (StreamOverlap, "two chains")], issues.Select(issue => (issue.Code, issue.MethodId)));
        Assert.All(issues, issue => Assert.Contains("as 'two chains' did for 'original'", issue.Message, StringComparison.Ordinal));
    }

    [Fact]
    public void ACopyWithNewKeysAndOrderIsSuspected()
    {
        var copy = Original.Reverse().Select((cell, row) => cell with { Id = $"x{row}" }).ToArray();
        var request = Replicate(OriginalRun(), 9203, [8, 10, 12], 10);
        var check = Plan().Check(Data(copy), request);
        var issue = Assert.Single(check.Issues);
        Assert.Equal((SuspectedReuse, IssueScope.Comparison, true, null), (issue.Code, issue.Scope, issue.IsBlocking, issue.MethodId));
        Assert.True(check.IsValid);

        // Each method can still run.
        var bound = Plan().Bind(Data(copy), request);
        Assert.Equal((false, false), (bound.IsBlocked(Wald), bound.IsBlocked(Nuts)));
        Assert.Equal(SuspectedReuse, Assert.Single(bound.Notes).Code);

        // Another study with the same grid gives no issue if one count differs.
        copy[4] = copy[4] with { Successes = 6 };
        Assert.Empty(Plan().Check(Data(copy), request).Issues);
    }

    [Fact]
    public void WithoutAGridOnlyTheSameRowsAreFound()
    {
        var plan = AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Plan().Estimands[0]).WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
        var request = RunRequest.Replicate(Finish(plan.Bind(Data(Original, "original"), RunRequest.Original(1))), 1, Evidence);
        Assert.Equal([SuspectedReuse], Codes(plan.Check(Data(Original), request)));

        var issue = Assert.Single(plan.Check(Data([.. Original.Reverse()]), request).Issues);
        Assert.Equal((ReuseNotChecked, IssueScope.Comparison, false), (issue.Code, issue.Scope, issue.IsBlocking));
    }

    [Fact]
    public void AReplicationNeedsAnotherStudyAndTheSamePlan()
    {
        var request = Replicate(OriginalRun(), 9203);
        AssertRefused(SameStudy, Plan(), Data(Replication, "original"));
        AssertRefused(PlanChanged, Plan(Center.Mean), Data(Replication));
        AssertRefused(PlanChanged, Plan().WithMethod(MethodSpec.Create("more", "k", 1, Effect)), Data(Replication));

        // The same plan from a file is the same plan.
        using var file = new MemoryStream();
        Plan().Save(file);
        file.Position = 0;
        Assert.Empty(AnalysisPlan.Load(file).Check(Data(Replication), request).Issues);

        void AssertRefused(RunIssueCode code, AnalysisPlan plan, StudyData data)
        {
            var check = plan.Check(data, request);
            var issue = Assert.Single(check.Issues, issue => issue.IsBlocking);
            Assert.Equal((code, IssueScope.Plan, false), (issue.Code, issue.Scope, check.IsValid));
            Assert.Throws<InvalidOperationException>(check.ThrowIfInvalid);
            Assert.Throws<InvalidOperationException>(() => plan.Bind(data, request));
        }
    }

    [Fact]
    public void OnlyWhatStopsTheBindingIsInTheException()
    {
        var data = Data([.. Replication.Skip(1)]);
        var check = Plan().Check(data, Replicate(OriginalRun(), 4101));
        Assert.Equal([StreamOverlap, MissingCell], Codes(check));
        var message = Assert.Throws<InvalidOperationException>(check.ThrowIfInvalid).Message;
        Assert.Contains("MissingCell", message, StringComparison.Ordinal);
        Assert.DoesNotContain("StreamOverlap", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReplicationNeedsEvidence()
    {
        var original = OriginalRun();
        Assert.Throws<ArgumentNullException>("original", () => RunRequest.Replicate(null!, 1, Evidence));
        Assert.Throws<ArgumentNullException>("evidence", () => RunRequest.Replicate(original, 1, null!));
        Assert.Throws<ArgumentException>("evidence", () => RunRequest.Replicate(original, 1, " "));
        Assert.Throws<ArgumentException>("evidence", () => RunRequest.Replicate(original, 1, "\ud800"));
        Assert.Equal("a\\u000Ab", RunRequest.Replicate(original, 1, "a\nb").Parent!.Evidence);
    }

    [Fact]
    public void AReplicationCanBeReplicated()
    {
        var first = Plan().Bind(Data(Replication, "first"), Replicate(OriginalRun(), 9203));
        var request = RunRequest.Replicate(Finish(first), 4101, Evidence).WithExpectedGrid(OriginalRequest.ExpectedGrid!);
        Assert.Equal("first", request.Parent!.StudyId);

        // The check looks only at the record that it was given, and not at the study before that.
        Assert.Empty(Plan().Check(Data(Original, "second"), request).Issues);
    }

    internal static RunRecord OriginalRun()
    {
        var bound = Plan().Bind(Data(Original, "original"), OriginalRequest);
        return Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()]), MethodOutcome.Succeeded(bound, Nuts, [NutsEffect()]));
    }

    internal static RunRequest Replicate(RunRecord original, ulong seed) => Replicate(original, seed, [10, 12, 14], 20);

    internal static RunRequest Replicate(RunRecord original, ulong seed, double[] ages, int trials) =>
        RunRequest.Replicate(original, seed, Evidence).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], ages, trials));

    private static IEnumerable<RunIssueCode> Codes(PlanCheck check) => check.Issues.Select(issue => issue.Code);
}
