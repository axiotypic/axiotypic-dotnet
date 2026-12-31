// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.Plans.RunIssueCode;
using static Axiotypic.Statistics.Modeling.ReplicateTests;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;
using static Axiotypic.Statistics.Modeling.RunRecordTests;

namespace Axiotypic.Statistics.Modeling;

public sealed class StudyHistoryTests
{
    [Fact]
    public void TheOrderOfTheRecordsDoesNotChangeTheLinks()
    {
        var (first, failed, last) = Three();
        foreach (var records in new[] { new[] { first, failed, last }, [last, failed, first], [failed, last, first] })
        {
            var history = StudyHistory.Create(records);
            Assert.Equal([first, failed, last], history.Attempts.Select(attempt => attempt.Record));
            Assert.Equal([1, 2, 3], history.Attempts.Select(attempt => attempt.Number));
            Assert.Equal([null, history.Attempts[0], history.Attempts[1]], history.Attempts.Select(attempt => attempt.Earlier));
            Assert.Equal(records.Length, history.Attempts.Select(attempt => attempt.RunFingerprint).Distinct().Count());
            Assert.Same(history.Attempts[0], history.Primary);
            Assert.Equal(first.ComputeFingerprint(), history.Primary.RunFingerprint);
            Assert.Empty(history.Primary.PlanDifferences);
            Assert.Equal(["\"task-success-v2\"", "2"], history.Attempts[1].PlanDifferences.Select(difference => difference.Later));
            Assert.Equal(["\"task-success-v1\"", "1"], history.Attempts[2].PlanDifferences.Select(difference => difference.Later));
        }

        // Two alternatives can follow the same run, and then keep the order in which they were given.
        var other = Again(first, Plan(), 4109, "Another seed");
        Assert.Equal([first, other, failed], StudyHistory.Create(other, failed, first).Attempts.Select(attempt => attempt.Record));
        Assert.Equal([first, other, failed], StudyHistory.Create(other, first, failed).Attempts.Select(attempt => attempt.Record));
        Assert.Equal([first, failed, last, other], StudyHistory.Create(last, failed, other, first).Attempts.Select(attempt => attempt.Record));
        Assert.Equal([first], StudyHistory.Create(first).Attempts.Select(attempt => attempt.Record));
    }

    [Fact]
    public void AMissingOrChangedRecordIsFound()
    {
        var (first, failed, last) = Three();
        Refuses("no record here is that run", first, last);
        Refuses("no record here is that run", failed, last);

        // Someone makes the failed attempt look canceled. The hash in the next record is then not the one of this record.
        var changed = Load(Text(failed).Replace("\"status\":\"failed\",\"reason\":\"No draws\"", "\"status\":\"canceled\"", StringComparison.Ordinal), failed);
        Assert.Equal(MethodStatus.Canceled, changed.Outcomes[1].Status);
        Refuses("It is missing, or someone changed it.", first, changed, last);

        // Someone changes the link itself, which repeats the seed of the earlier run.
        var link = Load(Text(failed).Replace("\"seed\":\"4101\"", "\"seed\":\"4100\"", StringComparison.Ordinal), failed);
        Assert.Equal(4100UL, link.Request.Reanalyzed!.Seed);
        Refuses("gives another seed for the earlier run", first, link);
    }

    [Fact]
    public void EveryAttemptNeedsTheSameRows()
    {
        // The first run has no age, so neither link shows that the two later ones have other ages.
        var data = Data(Original, "original");
        var first = Finish(ReanalysisTests.GroupsOnly().Bind(data, RunRequest.Original(1)));
        var swapped = Original;
        (swapped[0], swapped[2]) = (swapped[0] with { Age = 12 }, swapped[2] with { Age = 8 });
        var second = Finish(Plan().Bind(data, ReanalysisTests.Reanalyze(first, 4102)));
        var third = Finish(ChangedPlan().Bind(Data(swapped, "original"), ReanalysisTests.Reanalyze(first, 4103)));
        Assert.Equal(2, StudyHistory.Create(first, second).Attempts.Count);
        Assert.Equal(2, StudyHistory.Create(first, third).Attempts.Count);
        Refuses("use the same columns and have other rows", first, second, third);

        // A file can give a number of rows that the earlier run did not have. A plan with a grid would not allow it.
        var original = OriginalRun();
        var groups = Finish(ReanalysisTests.GroupsOnly().Bind(data, RunRequest.Reanalyze(original, 1, AnalysisKind.Exploratory, "r")));
        Assert.Equal(2, StudyHistory.Create(original, groups).Attempts.Count);
        var fewer = Load(Text(groups).Replace("\"rows\":9", "\"rows\":8", StringComparison.Ordinal), groups);
        Assert.Equal(8, fewer.RowCount);
        Refuses("has 8 rows, and that of the first run has 9", original, fewer);

        // A file can also leave out the older rows, which its link should have.
        var last = Finish(Plan().Bind(data, ReanalysisTests.Reanalyze(groups, 4104)));
        Assert.Equal(3, StudyHistory.Create(original, groups, last).Attempts.Count);
        var text = Text(last);
        var start = text.IndexOf(",\"olderRows\"", StringComparison.Ordinal);
        var end = text.IndexOf("},\"environment\"", StringComparison.Ordinal) - 1;
        Refuses("gives another list of older rows", original, groups, Load(text[..start] + text[end..], last));
    }

    [Fact]
    public void OnlyAttemptsAtOneStudyAreTaken()
    {
        var (first, failed, _) = Three();
        Assert.Throws<ArgumentNullException>("records", () => StudyHistory.Create(null!));
        Assert.Throws<ArgumentNullException>("records", () => StudyHistory.Create(first, null!));
        Refuses("Give the record of the first run.");
        Refuses("is there twice", first, failed, first);

        // Another cohort, and a second analysis that names no earlier one, are not later attempts.
        var replication = Finish(Plan().Bind(Data(Replication), Replicate(first, 9203)));
        Refuses("both name no earlier run", first, replication);
        Refuses("both name no earlier run", first, Finish(ChangedPlan().Bind(Data(Original, "original"), OriginalRequest)));

        // A replay repeats an attempt, and no attempt can start from one.
        var replay = Finish(Plan().Bind(Data(Original, "original"), RunRequest.Replay(first)));
        Refuses("is a replay", first, replay);
        Refuses("is a replay", replay);
        Assert.Throws<ArgumentException>("earlier", () => ReanalysisTests.Reanalyze(replay, 1));

        // The first run can itself replicate an earlier study.
        var later = Finish(ChangedPlan().Bind(Data(Replication),
            RunRequest.Reanalyze(replication, 9204, AnalysisKind.Planned, "r").WithExpectedGrid(replication.Request.ExpectedGrid!)));
        Assert.Equal(2, StudyHistory.Create(later, replication).Attempts.Count);
    }

    [Fact]
    public void AComparisonHasEveryAttemptAndSaysWhyOneHasNoEstimate()
    {
        var (first, failed, last) = Three();
        var comparison = StudyHistory.Create(first, failed, last).Compare(Effect);
        Assert.Same(first.Plan.Estimands[0], comparison.Estimand);
        Assert.Equal([(1, Wald), (1, Nuts), (2, Wald), (2, Nuts), (3, Wald), (3, Nuts)],
            comparison.Estimates.Select(item => (item.Attempt.Number, item.MethodId!)));
        Assert.Equal([1.239, 0.917, null, null, null, 0.917], comparison.Estimates.Select(item => item.Effect?.Estimate));
        Assert.Equal([null, null, EstimateUnavailable, EstimateUnavailable, EstimateUnavailable, null], comparison.Estimates.Select(item => item.Issue?.Code));
        Assert.Equal((true, IssueScope.Comparison, Nuts),
            (comparison.Estimates[3].Issue!.IsBlocking, comparison.Estimates[3].Issue!.Scope, comparison.Estimates[3].Issue!.MethodId));
        Assert.EndsWith("Its status is Failed. No draws", comparison.Estimates[3].Issue!.Message, StringComparison.Ordinal);
        Assert.Empty(comparison.Notes);

        Assert.Throws<ArgumentException>("estimandId", () => StudyHistory.Create(first).Compare("other"));
        Assert.Throws<ArgumentNullException>("estimandId", () => StudyHistory.Create(first).Compare(null!));
    }

    [Fact]
    public void AnAnswerToAnotherQuestionIsLeftOut()
    {
        var first = OriginalRun();

        // The same name, with another age, another age unit or no age at all, is another question.
        Assert.Contains("estimand 'B-A-at-12'", Issue(Asked(Plan(Center.At(10), Estimand.LogOddsRatio(Effect, At(10, "B"), At(10, "A"))))), StringComparison.Ordinal);
        Assert.Contains("estimand 'B-A-at-12'", Issue(Asked(ReanalysisTests.GroupsOnly())), StringComparison.Ordinal);
        var months = AnalysisPlan.Create("months", Formula(Center.At(10))).WithUnit("age", "month").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Plan().Estimands[0]).WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
        Assert.Contains("\"month\"", Issue(Asked(months, "month")), StringComparison.Ordinal);

        // The model, its coding and leave to extrapolate do not change the question.
        Assert.Null(Issue(Asked(Plan(Center.Mean, Estimand.LogOddsRatio(Effect, At(12, "B"), At(12, "A")).AllowExtrapolation()))));

        // A plan that does not ask for it at all still has its place in the list.
        var other = AnalysisPlan.Create("other", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio("C-A", At(12, "C"), At(12, "A"))).WithMethod(MethodSpec.Create(Wald, "k", 1, "C-A"));
        var bound = other.Bind(Data(Original, "original"), RunRequest.Reanalyze(first, 1, AnalysisKind.Exploratory, "r"));
        var item = StudyHistory.Create(first, Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect("C-A")]))).Compare(Effect).Estimates[^1];
        Assert.Equal((2, null, null, EstimateUnavailable), (item.Attempt.Number, item.MethodId, item.Effect, item.Issue!.Code));

        RunRecord Asked(AnalysisPlan plan, string unit = "year")
        {
            var request = RunRequest.Reanalyze(first, 1, AnalysisKind.Exploratory, "r");
            var data = StudyData.FromFrame("original", "v1", Frame(Original)).WithUnit("age", unit);
            var study = plan.Bind(data, plan.Sample!.GroupColumn is null ? request : request.WithExpectedGrid(OriginalRequest.ExpectedGrid!));
            return Finish(study, MethodOutcome.Succeeded(study, Wald, [WaldEffect()]));
        }

        string? Issue(RunRecord record)
        {
            var estimate = StudyHistory.Create(first, record).Compare(Effect).Estimates.Single(item => item.Attempt.Number == 2 && item.MethodId == Wald);
            Assert.Equal(estimate.Issue is null, estimate.Effect is not null);
            Assert.Equal(estimate.Issue is null ? null : EstimateNotComparable, estimate.Issue?.Code);
            return estimate.Issue?.Message;
        }
    }

    [Fact]
    public void AnotherOutcomeIsAnotherQuestion()
    {
        var first = OriginalRun();
        var failures = AnalysisPlan.Create("failures", Modeling.Formula.Binomial("failures", "trials").On(Modeling.Formula.Intercept +
                (Modeling.Formula.Continuous<double>("age", Center.At(10)) * Modeling.Formula.Categorical<string>("group", Coding.Treatment("A"), ["A", "B", "C"]))))
            .WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell")).WithEstimand(Plan().Estimands[0])
            .WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
        var frame = Frame(Original);
        frame.Add(DataFrames.Series.Create(Original.Select(cell => cell.Trials - cell.Successes).ToArray(), name: "failures"));
        var bound = failures.Bind(StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year"), RunRequest.Reanalyze(first, 1, AnalysisKind.Exploratory, "r"));
        var record = Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()]));
        var item = StudyHistory.Create(first, record).Compare(Effect).Estimates[^1];
        Assert.Equal((null, EstimateNotComparable), (item.Effect, item.Issue!.Code));
        Assert.Contains("\"failures\"", item.Issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SharedRandomNumbersGiveANote()
    {
        // Attempt 2 has the seed of attempt 1, and attempt 3 has its own.
        var first = OriginalRun();
        var second = Again(first, ChangedPlan(), 4101, "A wider prior");
        var third = Again(second, Plan(), 4103, "Another seed");
        var note = Assert.Single(StudyHistory.Create(first, second, third).Compare(Effect).Notes);
        Assert.Equal((StreamOverlap, false, Nuts), (note.Code, note.IsBlocking, note.MethodId));
        Assert.Equal("Attempt 2: the method 'nuts' used some of the same random numbers as 'nuts' in attempt 1.", note.Message);

        // The numbers of an attempt that never drew any cannot be used again.
        var idle = Finish(Plan().Bind(Data(Original, "original"), OriginalRequest));
        Assert.Empty(StudyHistory.Create(idle, Again(idle, ChangedPlan(), 4101, "r")).Compare(Effect).Notes);

        // With unknown streams, another seed does not help.
        var unknown = OriginalRun(UnknownPlan());
        note = Assert.Single(StudyHistory.Create(unknown, Again(unknown, Plan(), 4102, "r")).Compare(Effect).Notes);
        Assert.Equal((StreamIdentityUnknown, false, Nuts), (note.Code, note.IsBlocking, note.MethodId));
        Assert.Contains("nobody can tell", note.Message, StringComparison.Ordinal);

        // Attempt 3 can share numbers with attempt 1, and surely shares some with attempt 2. The note says what is sure.
        second = Again(unknown, Plan(), 4102, "r");
        var notes = StudyHistory.Create(unknown, second, Again(second, ChangedPlan(), 4102, "r")).Compare(Effect).Notes;
        Assert.Equal([StreamIdentityUnknown, StreamOverlap], notes.Select(note => note.Code));
        Assert.Equal("Attempt 3: the method 'nuts' used some of the same random numbers as 'nuts' in attempt 2.", notes[1].Message);
    }

    [Fact]
    public void TheTextKeepsEveryAttemptAndItsReason()
    {
        var (first, failed, last) = Three();
        var history = StudyHistory.Create(first, failed, last);
        var text = history.ToString();
        Assert.Contains("Attempts: 3.", text, StringComparison.Ordinal);
        Assert.Contains("Attempt 2. Reason: A wider prior.", text, StringComparison.Ordinal);
        Assert.Contains("Attempt 3. Reason: The wider prior gave no draws.", text, StringComparison.Ordinal);
        Assert.Contains("First run", text, StringComparison.Ordinal);
        Assert.Contains("Exploratory", text, StringComparison.Ordinal);
        Assert.DoesNotContain("run-v1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("rows-v1", text, StringComparison.Ordinal);

        // A limit on rows applies to the reasons and never hides an attempt.
        var comparison = history.Compare(Effect);
        var limited = TextContentWriter.Render(comparison.ToContent(ContentOptions.Default with { MaxRows = 1 }));
        Assert.Equal(6, comparison.Estimates.Count);
        Assert.Equal(2, limited.Split("Exploratory").Length - 1);
        Assert.Contains("not independent evidence", comparison.ToString(), StringComparison.Ordinal);
        Assert.Contains("No draws", comparison.ToString(), StringComparison.Ordinal);
    }

    // The first run, a planned alternative that failed, and an attempt that nobody planned.
    private static (RunRecord First, RunRecord Failed, RunRecord Last) Three()
    {
        var first = OriginalRun();
        var bound = ChangedPlan().Bind(Data(Original, "original"), ReanalysisTests.Reanalyze(first, 4102));
        var failed = Finish(bound, MethodOutcome.Failed(bound, Nuts, "No draws"));
        return (first, failed, Again(failed, Plan(), 4103, "The wider prior gave no draws"));
    }

    private static RunRecord Again(RunRecord earlier, AnalysisPlan plan, ulong seed, string reason)
    {
        var bound = plan.Bind(Data(Original, "original"),
            RunRequest.Reanalyze(earlier, seed, AnalysisKind.Exploratory, reason).WithExpectedGrid(OriginalRequest.ExpectedGrid!));
        return Finish(bound, MethodOutcome.Succeeded(bound, Nuts, [NutsEffect()]));
    }

    private static void Refuses(string message, params RunRecord[] records) =>
        Assert.Contains(message, Assert.Throws<ArgumentException>(nameof(records), () => StudyHistory.Create(records)).Message, StringComparison.Ordinal);

    private static string Text(RunRecord record) => SavedRunTests.Content(SavedRunTests.Bytes(record));

    // Writes changed content with a new checksum, as someone with this library could.
    private static RunRecord Load(string content, RunRecord record) =>
        SavedRunTests.Load(SavedRunTests.Build(content, SavedRunTests.PlanText(record.Plan), earlierPlan: SavedRunTests.PlanText(record.Request.Reanalyzed!.Plan)));
}
