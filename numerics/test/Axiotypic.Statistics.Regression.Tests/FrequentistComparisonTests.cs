// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Regression;

public sealed class FrequentistComparisonTests
{
    private const string Evidence = "Other schools";

    [Fact]
    public void TheExampleGivesTheReferenceChange()
    {
        // docs/statistical-replication.md has these values, from GLM fits in R.
        var original = First();
        var comparison = Compare(original, Second(original));
        var change = comparison.Change!;
        Assert.Equal(-0.10312051712432213, change.Estimate, 1e-9);
        Assert.Equal(0.95259500454627133, StandardError(change), 1e-9);
        Assert.Equal((-1.970, 1.764), (Math.Round(change.Lower, 3), Math.Round(change.Upper, 3)));
        Assert.Equal((EstimateKind.MaximumLikelihood, 0.95, Effect), (change.Kind, change.Level, change.EstimandId));
        Assert.Equal(1.2390774317791506, comparison.OriginalEffect!.Estimate, 1e-9);
        Assert.Equal(1.1359569146548285, comparison.ReplicationEffect!.Estimate, 1e-9);
        Assert.Equal(Evidence, comparison.Evidence);
        Assert.Empty(comparison.Issues);
        Assert.Empty(comparison.PlanDifferences);
    }

    [Fact]
    public void TheVariancesAreAddedAtTheLevelOfTheMethod()
    {
        // The standard errors 3 and 4 give 5. Half of a normal distribution lies within 0.67448975 standard errors.
        var plan = Only(WaldLogit.Plan(Wald, new(), 0.5, Effect));
        var original = Record(plan, Original, OriginalRequest, "original", bound => ByHand(bound, 1, 3, 0.5));
        var change = Compare(original, Record(plan, Replication, Replicate(original), "replication", bound => ByHand(bound, 5, 4, 0.5))).Change!;
        Assert.Equal((4, 5, 0.5), (change.Estimate, StandardError(change), change.Level));
        Assert.Equal(4 - (5 * 0.6744897501960817), change.Lower, 1e-12);
        Assert.Equal(4 + (5 * 0.6744897501960817), change.Upper, 1e-12);
    }

    [Fact]
    public void ASamplerThatIsBlockedLeavesTheWaldChange()
    {
        // The same seed blocks the sampler, and the Wald method draws no random numbers.
        var original = Record(Plan(), Original, OriginalRequest, "original", Fit,
            bound => MethodOutcome.Succeeded(bound, Nuts, [ReportedEffect.Create(Effect, EstimateKind.PosteriorMean, 1, 0.95, 0, 2)]));
        var expected = Compare(original, Second(original)).Change!;
        var partial = Record(Plan(), Replication, Replicate(original, seed: 4101), "replication", Fit,
            bound => MethodOutcome.Blocked(bound, Nuts, bound.Notes.Single(note => note.MethodId == Nuts).ToString()));
        Assert.Equal(RunStatus.Partial, partial.Status);
        Assert.StartsWith("StreamOverlap", partial.Outcomes[1].Reason, StringComparison.Ordinal);
        foreach (var comparison in new[] { Compare(original, partial), Compare(Reload(original), Reload(partial)) })
        {
            Assert.Empty(comparison.Issues);
            Assert.Equal((expected.Estimate, expected.Lower, expected.Upper), (comparison.Change!.Estimate, comparison.Change.Lower, comparison.Change.Upper));
        }
    }

    [Fact]
    public void ACopyWithOtherKeysInAnotherOrderHasNoChange()
    {
        var original = First();
        var copy = Original.Reverse().Select((cell, i) => cell with { Id = $"new{i}" }).ToArray();
        foreach (var isReloaded in new[] { false, true })
        {
            var second = Study(copy);
            var comparison = isReloaded ? Compare(Reload(original), Reload(second)) : Compare(original, second);
            AssertHeldBack(comparison, RunIssueCode.SuspectedReuse);
            Assert.Equal(comparison.OriginalEffect!.Estimate, comparison.ReplicationEffect!.Estimate, 1e-9);
            Assert.Equal(Evidence, comparison.Evidence);
        }

        copy[0] = copy[0] with { Successes = copy[0].Successes - 1 };
        Assert.NotNull(Compare(original, Study(copy)).Change);

        RunRecord Study(Cell[] cells) => Record(Plan(), cells,
            RunRequest.Replicate(original, 9203, Evidence).WithExpectedGrid(OriginalRequest.ExpectedGrid!), "replication", Fit);
    }

    [Fact]
    public void ARecordThatDoesNotReplicateTheFirstHasNoChange()
    {
        var original = First();
        var second = Second(original);
        AssertOther("does not say that it replicates", original, Record(Plan(), Replication, ReplicationRequest, "replication", Fit));
        AssertOther("does not say that it replicates", second, original);
        AssertOther("The study of that run", Record(Plan(), Original, OriginalRequest, "another", Fit), second);
        AssertOther("The seed of that run", Record(Plan(), Original, Request(1, [8, 10, 12], 10), "original", Fit), second);
        AssertOther("The data of that run", Record(Plan(), [.. Original.Reverse()], OriginalRequest, "original", Fit), second);
        AssertOther("The plan of that run", Record(Plan(Center.At(9)), Original, OriginalRequest, "original", Fit), second);
        var later = Plan().Bind(StudyData.FromFrame("original", "v2", Frame(Original)).WithUnit("age", "year"), OriginalRequest);
        AssertOther("The version of the data of that run", Finish(later, Fit), second);

        static void AssertOther(string words, RunRecord first, RunRecord second)
        {
            var comparison = Compare(first, second);
            AssertHeldBack(comparison, RunIssueCode.NotAReplication);
            Assert.Contains(words, comparison.Issues[0].Message, StringComparison.Ordinal);
            Assert.Null(comparison.Evidence);
            Assert.NotNull(comparison.OriginalEffect);
            Assert.NotNull(comparison.ReplicationEffect);
        }
    }

    [Fact]
    public void TheFirstRecordMustHaveStartedTheMethodsNamedByTheReplication()
    {
        var original = First();
        var silent = Record(Plan(), Original, OriginalRequest, "original");
        var other = Record(Plan(), Original, OriginalRequest, "original", bound => MethodOutcome.Canceled(bound, Nuts));
        foreach (var parent in new[] { silent, other })
        {
            var second = Second(parent);
            foreach (var comparison in new[] { Compare(original, second), Compare(Reload(original), Reload(second)) })
            {
                AssertHeldBack(comparison, RunIssueCode.NotAReplication);
                Assert.Null(comparison.Evidence);
            }
        }
    }

    [Fact]
    public void AChangeInAnotherPartOfThePlanIsANote()
    {
        var other = Estimand.LogOddsRatio("C-A-at-12", At(12, "C"), At(12, "A"));
        var later = Plan().WithEstimand(other).WithMethod(MethodSpec.Create("extra", "x", 1, other.Id));
        var original = First();
        var second = Record(later, Replication, Replicate(original).WithPlanChange(PlanChangeKind.PlannedAmendment, "r"), "replication", Fit);
        var comparison = Compare(original, Reload(second));
        Assert.Equal(-0.10312051712432213, comparison.Change!.Estimate, 1e-9);
        var note = Assert.Single(comparison.Issues);
        Assert.Equal((RunIssueCode.PlanChanged, false), (note.Code, note.IsBlocking));
        Assert.Contains("method 'extra': added", note.Message, StringComparison.Ordinal);
        // A read-only wrapper can expose the list retained by the comparison.
        if (comparison.PlanDifferences is System.Collections.ICollection collection)
        {
            Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)collection.SyncRoot).Clear());
        }

        Assert.Equal([PlanPart.Estimand, PlanPart.Method], comparison.PlanDifferences.Select(difference => difference.Part));
        Assert.True(second.Notes.Single().IsBlocking);
    }

    [Fact]
    public void AChangeThatTheComparisonUsesHasNoChange()
    {
        var original = Record(Only(WaldLogit.Plan(Wald, new(), 0.95, Effect)), Original, OriginalRequest, "original", Fit);
        AssertChanged(Only(WaldLogit.Plan(Wald, new(), 0.9, Effect)));
        AssertChanged(Only(WaldLogit.Plan(Wald, new() { MaxIterations = 60 }, 0.95, Effect)));
        AssertChanged(Only(WaldLogit.Plan(Wald, new(), 0.95, Effect), Center.At(11)));
        AssertChanged(Only(WaldLogit.Plan(Wald, new(), 0.95, Effect), effect: Estimand.LogOddsRatio(Effect, At(12, "C"), At(12, "A"))));

        void AssertChanged(AnalysisPlan later)
        {
            var second = Record(later, Replication, Replicate(original).WithPlanChange(PlanChangeKind.PlannedAmendment, "r"), "replication", Fit);
            var comparison = Compare(original, second);
            AssertHeldBack(comparison, RunIssueCode.PlanChanged);
            Assert.NotNull(comparison.ReplicationEffect);
            Assert.NotEmpty(comparison.PlanDifferences);
        }
    }

    [Fact]
    public void AStudyWithNoEstimateGivesItsReason()
    {
        var original = First();
        var request = RunRequest.Replicate(original, 9203, Evidence).WithExpectedGrid(BinomialGrid.Create(["A", "B"], [10, 12, 14], 20));
        var second = Record(Plan(), [.. Replication.Where(cell => cell.Group != "C")], request, "replication", Fit);
        var comparison = Compare(original, second);
        AssertHeldBack(comparison, RunIssueCode.EstimateUnavailable);
        Assert.Contains("linearly dependent", comparison.Issues[0].Message, StringComparison.Ordinal);
        Assert.NotNull(comparison.OriginalEffect);
        Assert.Null(comparison.ReplicationEffect);

        var silent = Record(Plan(), Original, OriginalRequest, "original");
        var both = Compare(silent, Record(Plan(), Replication, Replicate(silent), "replication"));
        AssertHeldBack(both, RunIssueCode.EstimateUnavailable, RunIssueCode.EstimateUnavailable);
        Assert.Contains("Its status is NotAttempted.", both.Issues[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEstimateThatWaldLogitDoesNotGiveIsHeldBack()
    {
        AssertUnusable("standardError", bound => ByHand(bound, 1, null));
        AssertUnusable("standardError", bound => ByHand(bound, 1, 0));
        AssertUnusable("level 0.95", bound => ByHand(bound, 1, 1, 0.9));
        AssertUnusable("MaximumLikelihood", bound => ByHand(bound, 1, 1, kind: EstimateKind.PosteriorMean));
        AssertUnusable("too large", bound => ByHand(bound, -1e308, 1));
        AssertUnusable("too large", bound => ByHand(bound, 1, 1e308));

        static void AssertUnusable(string words, Func<BoundAnalysis, MethodOutcome> outcome)
        {
            var original = Record(Plan(), Original, OriginalRequest, "original", outcome);
            var second = Record(Plan(), Replication, Replicate(original), "replication", bound => ByHand(bound, 1e308, 1e308));
            var comparison = Compare(original, second);
            AssertHeldBack(comparison, RunIssueCode.EstimateNotComparable);
            Assert.Contains(words, comparison.Issues[0].Message, StringComparison.Ordinal);
            Assert.NotNull(comparison.OriginalEffect);
        }
    }

    [Fact]
    public void APlanWithNoGridGivesANote()
    {
        var plan = AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Plan().Estimands[0]).WithMethod(WaldLogit.Plan(Wald, new(), 0.95, Effect));
        var original = Record(plan, Original, RunRequest.Original(1), "original", Fit);
        var comparison = Compare(original, Record(plan, Replication, RunRequest.Replicate(original, 2, Evidence), "replication", Fit));
        Assert.NotNull(comparison.Change);
        Assert.Equal((RunIssueCode.ReuseNotChecked, false), (comparison.Issues[0].Code, comparison.Issues[0].IsBlocking));
    }

    [Fact]
    public void AMethodThatIsNotWaldLogitIsRefused()
    {
        var original = First();
        var second = Second(original);
        Assert.Throws<ArgumentException>("methodId", () => FrequentistComparison.Independent(original, second, Nuts, Effect));
        Assert.Throws<ArgumentException>("methodId", () => FrequentistComparison.Independent(original, second, "x", Effect));
        Assert.Throws<ArgumentException>("estimandId", () => FrequentistComparison.Independent(original, second, Wald, "x"));
        Assert.Throws<ArgumentNullException>("original", () => FrequentistComparison.Independent(null!, second, Wald, Effect));
        Assert.Throws<ArgumentNullException>("replication", () => FrequentistComparison.Independent(original, null!, Wald, Effect));
        Assert.Throws<ArgumentNullException>("methodId", () => FrequentistComparison.Independent(original, second, null!, Effect));
        Assert.Throws<ArgumentNullException>("estimandId", () => FrequentistComparison.Independent(original, second, Wald, null!));

        var later = Record(Only(MethodSpec.Create(Wald, WaldLogit.Kind, 2, Effect)), Replication, ReplicationRequest, "replication");
        Assert.Throws<NotSupportedException>(() => Compare(original, later));
    }

    [Fact]
    public void TheTextHasBothEstimatesTheChangeAndEachIssue()
    {
        var original = Record(Plan(), Original, OriginalRequest, "a|b\n\u202Ec", bound => ByHand(bound, 1.5, 3));
        var second = Record(Plan(), Replication, Replicate(original), "replication", bound => ByHand(bound, 2.5, 4));
        var comparison = Compare(original, second);
        var change = comparison.Change!;
        var table = Assert.IsType<TableBlock>(comparison.ToContent(new() { MaxDigits = null, MaxRows = 1 }).Blocks[0]);
        Assert.Equal("Estimand 'B-A-at-12', method 'wald'", table.Title!.ToString());
        Assert.Equal(["Original 'a|b\n\u202Ec'", "1.5", "0", "3", "0.95"], table.Rows[0].Select(cell => cell.ToString()));
        Assert.Equal(["Replication 'replication'", "2.5", "0", "3", "0.95"], table.Rows[1].Select(cell => cell.ToString()));
        Assert.Equal(["Change", "1", change.Lower.ToString(CultureInfo.InvariantCulture), change.Upper.ToString(CultureInfo.InvariantCulture), "0.95"],
            table.Rows[2].Select(cell => cell.ToString()));
        Assert.Contains("Why the studies are independent: Other schools", comparison.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"a|b\n\u202Ec", comparison.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"a\|b\\n\\u202Ec", MarkdownContentWriter.Render(comparison), StringComparison.Ordinal);
        Assert.Contains(@"a|b\n\u202Ec", HtmlContentWriter.Render(comparison), StringComparison.Ordinal);
        var none = Compare(original, Record(Plan(), Replication, ReplicationRequest, "replication"));
        var missing = Assert.IsType<TableBlock>(none.ToContent(ContentOptions.Default).Blocks[0]);
        Assert.Equal("none", missing.Rows[1][1].ToString());
        Assert.Equal("none", missing.Rows[2][1].ToString());
        Assert.Equal(CellAlignment.End, missing.Columns[1].Alignment);
        Assert.Contains("NotAReplication", none.ToString(), StringComparison.Ordinal);
        Assert.Contains("Blocks comparison", none.ToString(), StringComparison.Ordinal);
    }

    private static FrequentistComparison Compare(RunRecord original, RunRecord replication) =>
        FrequentistComparison.Independent(original, replication, Wald, Effect);

    private static RunRecord First() => Record(Plan(), Original, OriginalRequest, "original", Fit);

    private static RunRecord Second(RunRecord original) => Record(Plan(), Replication, Replicate(original), "replication", Fit);

    private static RunRequest Replicate(RunRecord original, ulong seed = 9203) =>
        RunRequest.Replicate(original, seed, Evidence).WithExpectedGrid(ReplicationRequest.ExpectedGrid!);

    /// <summary>The plan of the example with only one method.</summary>
    private static AnalysisPlan Only(MethodSpec method, Center? center = null, Estimand? effect = null) =>
        AnalysisPlan.Create("p", Formula(center ?? Center.At(10))).WithUnit("age", "year").WithSample(Plan().Sample!)
            .WithEstimand(effect ?? Plan().Estimands[0]).WithMethod(method);

    private static MethodOutcome Fit(BoundAnalysis bound) => WaldLogit.Run(bound, Wald, TestContext.Current.CancellationToken).Outcome;

    private static MethodOutcome ByHand(BoundAnalysis bound, double estimate, double? error, double level = 0.95,
        EstimateKind kind = EstimateKind.MaximumLikelihood) =>
        MethodOutcome.Succeeded(bound, Wald, [ReportedEffect.Create(Effect, kind, estimate, level, 0, 3,
            error is { } value ? MethodValues.Empty.With("standardError", value) : null)]);

    private static RunRecord Record(AnalysisPlan plan, Cell[] cells, RunRequest request, string id, params Func<BoundAnalysis, MethodOutcome>[] methods) =>
        Finish(plan.Bind(Data(cells, id), request), methods);

    private static RunRecord Finish(BoundAnalysis bound, params Func<BoundAnalysis, MethodOutcome>[] methods)
    {
        var run = bound.StartRun();
        foreach (var method in methods)
        {
            run.Record(method(bound));
        }

        return run.Finish();
    }

    private static RunRecord Reload(RunRecord record)
    {
        using var stream = new MemoryStream();
        record.Save(stream);
        stream.Position = 0;
        return RunRecord.Load(stream);
    }

    private static double StandardError(ReportedEffect effect) =>
        effect.Details.TryGetNumber("standardError", out var error) ? error : throw new InvalidOperationException("There is no standard error.");

    private static void AssertHeldBack(FrequentistComparison comparison, params RunIssueCode[] codes)
    {
        Assert.Null(comparison.Change);
        Assert.Equal(codes, comparison.Issues.Select(issue => issue.Code));
        Assert.All(comparison.Issues, issue => Assert.Equal((IssueScope.Comparison, true), (issue.Scope, issue.IsBlocking)));
    }
}
