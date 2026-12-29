// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.Plans.RunIssueCode;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;
using static Axiotypic.Statistics.Modeling.RunRecordTests;

namespace Axiotypic.Statistics.Modeling;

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

    [Theory]
    [InlineData(4101)]
    [InlineData(9203)]
    public void UnknownStreamsBlockOnlyTheMethodThatDrawsRandomNumbers(ulong seed)
    {
        // A sampler with its own seed can draw the same numbers whatever the seed of the request.
        var plan = UnknownPlan();
        var request = Replicate(OriginalRun(plan), seed);
        Assert.Empty(request.Parent!.Streams);
        var check = plan.Check(Data(Replication), request);
        var issue = Assert.Single(check.Issues);
        Assert.Equal((StreamIdentityUnknown, IssueScope.Method, true, Nuts), (issue.Code, issue.Scope, issue.IsBlocking, issue.MethodId));
        Assert.EndsWith("as 'nuts' did for 'original', because the plan does not say which ones it draws.", issue.Message, StringComparison.Ordinal);
        check.ThrowIfInvalid();

        var bound = plan.Bind(Data(Replication), request);
        Assert.Equal((false, true), (bound.IsBlocked(Wald), bound.IsBlocked(Nuts)));
        Assert.Throws<ArgumentException>("methodId", () => MethodOutcome.Succeeded(bound, Nuts, [NutsEffect()]));
        Assert.Equal(StreamIdentityUnknown, Assert.Single(Finish(bound, MethodOutcome.Blocked(bound, Nuts, issue.Message)).Notes).Code);
    }

    [Fact]
    public void ALongNameIsNotRepeatedForEachMethod()
    {
        // Every sampler of the new plan would draw some of the numbers of the first one, so each message names that one.
        var name = new string('m', 10_000);
        var plan = PlanDifferenceTests.Change(("\"id\": \"nuts\"", $"\"id\": \"{name}\""));
        for (var i = 0; i < 50; i++)
        {
            plan = plan.WithMethod(MethodSpec.Create($"m{i}", "k", 1, Effect).WithStreams(RandomStreamOperation.BayesianFit, 1));
        }

        var first = plan.Bind(Data(Original, "original"), OriginalRequest);
        var original = Finish(first, MethodOutcome.Failed(first, name, "r"));
        var issues = plan.Check(Data(Replication), Replicate(original, 4101)).Issues;
        Assert.Equal(Enumerable.Repeat(StreamOverlap, 51), issues.Select(issue => issue.Code));
        Assert.All(issues.Skip(1), issue => Assert.InRange(issue.Message.Length, 1, 400));
        Assert.Contains($"as '{new string('m', 60)}...' did for 'original'", issues[50].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownStreamsMatterOnlyIfAnEarlierMethodDrewRandomNumbers()
    {
        // A first study has nothing to compare, and an earlier run in which only the Wald method started drew nothing.
        var plan = UnknownPlan();
        var bound = plan.Bind(Data(Original, "original"), OriginalRequest);
        Assert.Empty(bound.Notes);
        var original = Finish(bound, MethodOutcome.Failed(bound, Wald, "r"), MethodOutcome.Blocked(bound, Nuts, "r"));
        Assert.Empty(plan.Check(Data(Replication), Replicate(original, 4101)).Issues);

        // One that failed can have drawn some.
        original = Finish(bound, MethodOutcome.Failed(bound, Nuts, "r"));
        Assert.Equal([StreamIdentityUnknown], Codes(plan.Check(Data(Replication), Replicate(original, 9203))));
    }

    [Fact]
    public void AMethodWithKnownStreamsCannotBeComparedWithUnknownOnes()
    {
        // The later plan states the streams that the earlier one did not.
        var request = Replicate(OriginalRun(UnknownPlan()), 9203).WithPlanChange(PlanChangeKind.PlannedAmendment, "r");
        var issues = Plan().Check(Data(Replication), request).Issues;
        Assert.Equal([(PlanChanged, null), (StreamIdentityUnknown, Nuts)], issues.Select(issue => (issue.Code, issue.MethodId)));
        Assert.EndsWith("because the earlier plan does not say which ones that method drew.", issues[1].Message, StringComparison.Ordinal);

        // The bootstrap could share numbers with the sampler. With its old seed it certainly shares some with itself.
        var plan = UnknownPlan().WithMethod(MethodSpec.Create("bootstrap", "k", 1, Effect).WithStreams(RandomStreamOperation.RegressionParametricBootstrap, 9));
        var bound = plan.Bind(Data(Original, "original"), OriginalRequest);
        var original = Finish(bound, MethodOutcome.Failed(bound, Nuts, "r"), MethodOutcome.Failed(bound, "bootstrap", "r"));
        Assert.Equal([(StreamIdentityUnknown, Nuts), (StreamIdentityUnknown, "bootstrap")], Found(9203));
        Assert.Equal([(StreamIdentityUnknown, Nuts), (StreamOverlap, "bootstrap")], Found(4101));

        IEnumerable<(RunIssueCode, string?)> Found(ulong seed) =>
            plan.Check(Data(Replication), Replicate(original, seed)).Issues.Select(issue => (issue.Code, issue.MethodId));
    }

    [Fact]
    public void TwoPlansThatDisagreeAboutRandomNumbersCannotBeCompared()
    {
        // The sampler of this plan states no streams, which says that it draws no random numbers.
        var silent = PlanDifferenceTests.Change((",\n      \"streams\": " + PlanDifferenceTests.NutsStreams, ""));
        foreach (var (earlier, later) in new[] { (silent, Plan()), (Plan(), silent), (silent, UnknownPlan()) })
        {
            var issues = Check(OriginalRun(earlier), later);
            Assert.Equal([(PlanChanged, null), (StreamIdentityUnknown, Nuts)], issues.Select(issue => (issue.Code, issue.MethodId)));
            Assert.EndsWith("because only one of the two plans says that this method draws any.", issues[1].Message, StringComparison.Ordinal);
        }

        // If it never started, it drew nothing. A method of another kind can draw random numbers where the earlier one did not.
        var bound = silent.Bind(Data(Original, "original"), OriginalRequest);
        Assert.Equal([PlanChanged], Check(Finish(bound, MethodOutcome.Blocked(bound, Nuts, "r")), Plan()).Select(issue => issue.Code));
        Assert.Equal([PlanChanged], Check(OriginalRun(silent), PlanDifferenceTests.Change(("\"nuts-logit\"", "\"other\""))).Select(issue => issue.Code));

        static IReadOnlyList<RunIssue> Check(RunRecord original, AnalysisPlan plan) => plan.Check(Data(Replication),
            Replicate(original, 9203).WithPlanChange(PlanChangeKind.PlannedAmendment, "r")).Issues;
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
    public void AReplicationNeedsAnotherStudyAndTheSamePlanOrAReason()
    {
        var request = Replicate(OriginalRun(), 9203);
        AssertRefused(SameStudy, Plan(), Data(Replication, "original"));
        AssertRefused(PlanChangeUnexplained, Plan(Center.Mean), Data(Replication));
        AssertRefused(PlanChangeUnexplained, Plan().WithMethod(MethodSpec.Create("more", "k", 1, Effect)), Data(Replication));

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
    public void AChangedPlanWithAReasonHoldsBackOnlyTheComparison()
    {
        var original = OriginalRun();
        var request = Replicate(original, 9203).WithPlanChange(PlanChangeKind.PlannedAmendment, "A wider prior\nfor all");
        var parent = request.Parent!;
        Assert.Same(original.Plan, parent.Plan);
        Assert.Equal((PlanChangeKind.PlannedAmendment, "A wider prior\\u000Afor all"), (parent.PlanChange!.Kind, parent.PlanChange.Reason));
        Assert.Equal((original.RowFingerprint, original.ObservedCellFingerprint, Evidence), (parent.RowFingerprint, parent.ObservedCellFingerprint, parent.Evidence));

        var plan = ChangedPlan();
        var check = plan.Check(Data(Replication), request);
        var issue = Assert.Single(check.Issues);
        Assert.Equal((PlanChanged, IssueScope.Comparison, true, null), (issue.Code, issue.Scope, issue.IsBlocking, issue.MethodId));
        Assert.Contains("id: changed from \"task-success-v1\" to \"task-success-v2\"; " +
            "method 'nuts', settings.priorStandardDeviation: changed from 1 to 2.", issue.Message, StringComparison.Ordinal);
        Assert.True(check.IsValid);

        var bound = plan.Bind(Data(Replication), request);
        Assert.Equal((false, false), (bound.IsBlocked(Wald), bound.IsBlocked(Nuts)));
        Assert.Same(plan, Finish(bound).Plan);
        Assert.Null(Replicate(original, 9203).Parent!.PlanChange);
    }

    [Fact]
    public void AReasonForNoChangeIsRefused()
    {
        var request = Replicate(OriginalRun(), 9203).WithPlanChange(PlanChangeKind.ExploratoryAnalysis, "r");
        var check = Plan().Check(Data(Replication), request);
        var issue = Assert.Single(check.Issues);
        Assert.Equal((PlanUnchanged, IssueScope.Plan, true, false), (issue.Code, issue.Scope, issue.IsBlocking, check.IsValid));
    }

    [Fact]
    public void AReasonNeedsAnEarlierPlan()
    {
        var request = Replicate(OriginalRun(), 9203);
        Assert.Throws<InvalidOperationException>(() => RunRequest.Original(1).WithPlanChange(PlanChangeKind.PlannedAmendment, "r"));
        Assert.Throws<ArgumentNullException>("reason", () => request.WithPlanChange(PlanChangeKind.PlannedAmendment, null!));
        Assert.Throws<ArgumentException>("reason", () => request.WithPlanChange(PlanChangeKind.PlannedAmendment, " "));
        Assert.Throws<ArgumentOutOfRangeException>("kind", () => request.WithPlanChange((PlanChangeKind)2, "r"));

        // A grid and a reason can come in either order.
        var changed = request.WithPlanChange(PlanChangeKind.PlannedAmendment, "r");
        Assert.Same(request.ExpectedGrid, changed.ExpectedGrid);
        Assert.Same(changed.Parent, changed.WithExpectedGrid(OriginalRequest.ExpectedGrid!).Parent);
    }

    [Fact]
    public void AMessageListsOnlyTheFirstDifferences()
    {
        var plan = Enumerable.Range(0, 8).Aggregate(Plan(), (plan, i) => plan.WithMethod(MethodSpec.Create($"m{i}", "k", 1, Effect)));
        var message = Assert.Single(plan.Check(Data(Replication), Replicate(OriginalRun(), 9203)).Issues).Message;
        Assert.Contains("'m4'", message, StringComparison.Ordinal);
        Assert.DoesNotContain("'m5'", message, StringComparison.Ordinal);
        Assert.EndsWith("; and 3 more.", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"priorStandardDeviation\": 1", "\"priorStandardDeviation\": 2", SuspectedReuse)]
    [InlineData("\"center\": 10", "\"center\": 11", SuspectedReuse)]
    [InlineData("\"reference\": 0", "\"reference\": 1", SuspectedReuse)]
    [InlineData("\"unit\": \"year\"", "\"unit\": \"month\"", ReuseNotChecked)]
    [InlineData("\"C\"\n", "\"C\",\n\"D\"\n", ReuseNotChecked)]
    public void ACopyIsFoundOnlyIfBothGridsHaveTheSameColumns(string old, string replacement, RunIssueCode expected)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        var isMonth = replacement.Contains("month", StringComparison.Ordinal);
        var plan = isMonth ? PlanDifferenceTests.Change((old, replacement), ("\"age\": 12,", "\"age\": 144,"), ("\"age\": 12,", "\"age\": 144,"))
            : PlanDifferenceTests.Change((old, replacement));
        var months = isMonth ? 12 : 1;
        var hasD = replacement.Contains("\"D\"", StringComparison.Ordinal);

        // A change of unit or of the groups also changes the numbers or the rows of a copy, so its cells have another hash.
        Cell[] copy = [.. Original.Reverse().Select((cell, row) => cell with { Id = $"x{row}", Age = cell.Age * months })];
        if (hasD)
        {
            copy = [.. copy, new("d1", "D", 8, 1, 10), new("d2", "D", 10, 1, 10), new("d3", "D", 12, 1, 10)];
        }

        var request = RunRequest.Replicate(OriginalRun(), 9203, Evidence).WithPlanChange(PlanChangeKind.PlannedAmendment, "r")
            .WithExpectedGrid(BinomialGrid.Create(hasD ? ["A", "B", "C", "D"] : ["A", "B", "C"], [8 * months, 10 * months, 12 * months], 10));
        var issues = plan.Check(Data(copy, unit: isMonth ? "month" : "year"), request).Issues;
        Assert.Equal([PlanChanged, expected], issues.Where(issue => issue.Scope == IssueScope.Comparison).Select(issue => issue.Code));
        Assert.Equal(expected == ReuseNotChecked, issues[^1].Message.StartsWith("The two plans do not describe the same grid", StringComparison.Ordinal));
    }

    [Fact]
    public void AnEarlierPlanWithNoGridCannotShowACopy()
    {
        var plan = AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Plan().Estimands[0]).WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
        var original = Finish(plan.Bind(Data(Original, "original"), RunRequest.Original(1)));
        var request = Replicate(original, 9203, [8, 10, 12], 10).WithPlanChange(PlanChangeKind.PlannedAmendment, "A grid");
        Assert.Equal([PlanChanged, ReuseNotChecked], Codes(Plan().Check(Data([.. Original.Reverse()]), request)));

        // The same rows in the same order still show.
        Assert.Equal([PlanChanged, SuspectedReuse], Codes(Plan().Check(Data(Original), request)));
    }

    [Fact]
    public void TheStreamsOfAChangedPlanAreComparedWithThoseOfTheEarlierOne()
    {
        var request = Replicate(OriginalRun(), 4101).WithPlanChange(PlanChangeKind.PlannedAmendment, "r");
        var plan = PlanDifferenceTests.Change(("\"id\": \"nuts\"", "\"id\": \"other\""));
        var issues = plan.Check(Data(Replication), request).Issues;
        Assert.Equal([(PlanChanged, null), (StreamOverlap, "other")], issues.Select(issue => (issue.Code, issue.MethodId)));
        Assert.Contains("as 'nuts' did for 'original'", issues[1].Message, StringComparison.Ordinal);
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

    internal static RunRecord OriginalRun(AnalysisPlan? plan = null)
    {
        var bound = (plan ?? Plan()).Bind(Data(Original, "original"), OriginalRequest);
        return Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()]), MethodOutcome.Succeeded(bound, Nuts, [NutsEffect()]));
    }

    /// <summary>The plan of the example, whose sampler has unknown streams.</summary>
    internal static AnalysisPlan UnknownPlan() => PlanDifferenceTests.Change((PlanDifferenceTests.NutsStreams, "\"unknown\""));

    /// <summary>The plan of the example with a new name and a wider prior.</summary>
    internal static AnalysisPlan ChangedPlan() => PlanDifferenceTests.Change(("task-success-v1", "task-success-v2"),
        ("\"priorStandardDeviation\": 1", "\"priorStandardDeviation\": 2"));

    internal static RunRequest Replicate(RunRecord original, ulong seed) => Replicate(original, seed, [10, 12, 14], 20);

    internal static RunRequest Replicate(RunRecord original, ulong seed, double[] ages, int trials) =>
        RunRequest.Replicate(original, seed, Evidence).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], ages, trials));

    private static IEnumerable<RunIssueCode> Codes(PlanCheck check) => check.Issues.Select(issue => issue.Code);
}
