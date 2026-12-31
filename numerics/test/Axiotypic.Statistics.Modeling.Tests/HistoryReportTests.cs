// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.PublicReportTests;
using static Axiotypic.Statistics.Modeling.ReplicateTests;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;
using static Axiotypic.Statistics.Modeling.RunRecordTests;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Checks the report about one attempt from a <see cref="StudyHistory"/>.</summary>
public sealed class HistoryReportTests
{
    private const string Hash = "0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789abcdef";

    // The file of the second attempt, written out by hand. The other two have the first plan, which differs from that of the report.
    private const string VersionTwo = """
        {"format":"axiotypic.public-report","version":2,"kind":"planned",
        "code":"https://example.org/analysis, commit 4f2a","dataAccess":"Ask the data committee of the example.","remarks":[],
        "study":{"id":"original","revision":"v1","rows":9},"seed":"4102",
        "attempt":2,"attempts":[{"seed":"4101","status":"succeeded","plan":PLAN},
        {"follows":1,"kind":"planned","reason":"Pupil o7 needs a wider prior","seed":"4102","status":"unsuccessful"},
        {"follows":2,"kind":"exploratory","seed":"4103","status":"partial","plan":PLAN}],
        "environment":{"library":"0.25.0","runtime":".NET 11.0.1","operatingSystem":"Ubuntu 24.04.5 LTS","architecture":"x64","vectorBits":256},
        "notes":[],"significantDigits":3,
        "outcomes":[{"method":"wald","status":"notAttempted","effects":[],"details":[],"withheldDetails":0},
        {"method":"nuts","status":"failed","effects":[],"details":[],"withheldDetails":0}],
        "plan":LATER}
        """;

    [Fact]
    public void AReportOfOneAttemptListsAllOfThem()
    {
        var history = History();
        var report = PublicReport.Create(history, 3, Exploratory().ReleaseAttemptReason(history.Attempts[1]));
        Assert.Same(report.Attempts[2], report.Attempt);
        Assert.Equal(history.Attempts.Select(attempt => (attempt.Number, attempt.Earlier?.Number, attempt.Record.Plan, attempt.Record.Request.Seed, attempt.Record.Status)),
            report.Attempts.Select(attempt => (attempt.Number, attempt.Earlier?.Number, attempt.Plan, attempt.Seed, attempt.Status)));
        Assert.Equal([null, AnalysisKind.Planned, AnalysisKind.Exploratory], report.Attempts.Select(attempt => attempt.Kind));
        Assert.Equal([null, "Pupil o7 needs a wider prior", null], report.Attempts.Select(attempt => attempt.Reason));
        Assert.Equal(["\"task-success-v2\"", "2"], report.Attempts[1].PlanDifferences.Select(difference => difference.Later));
        Assert.Equal(["\"task-success-v1\"", "1"], report.Attempts[2].PlanDifferences.Select(difference => difference.Later));
        Assert.Equal((4103UL, 0.917), (report.Seed, Assert.Single(report.Outcomes[1].Effects).Estimate));

        // One record cannot say how many attempts there were.
        var single = PublicReport.Create(history.Primary.Record, Planned());
        Assert.Null(single.Attempt);
        Assert.Empty(single.Attempts);
        Assert.Contains("one record, which cannot say whether the authors analyzed the study again", Line(single), StringComparison.Ordinal);
        Assert.Contains("The authors list no other analysis", Line(PublicReport.Create(StudyHistory.Create(history.Primary.Record), 1, Planned())), StringComparison.Ordinal);
    }

    [Fact]
    public void NothingPrivateFromAnyAttemptIsInTheReport()
    {
        // The reason for the second attempt names a pupil, and the first and third one have estimates.
        var history = History();
        var report = PublicReport.Create(history, 2, Planned());
        string[] secrets = ["o7", "wider", "gave no draws", "run-v1", "rows-v1", "observed-cells-v1", "1.24", "0.917", OriginalRows[^64..],
            .. history.Attempts.Select(attempt => attempt.RunFingerprint[^64..])];
        foreach (var output in new[] { FileOf(report), report.ToString(), HtmlContentWriter.Render(report) })
        {
            Assert.All(secrets, secret => Assert.DoesNotContain(secret, output, StringComparison.Ordinal));
        }

        Assert.Equal(
            [
                "OtherAttempts: You cannot see what the other attempts at this study answered, or how much the answers differ.",
                "AttemptReason: The record says why there was an attempt 2.", "AttemptReason: The record says why there was an attempt 3.",
            ],
            report.Withheld.Where(item => item.Part is WithheldPart.OtherAttempts or WithheldPart.AttemptReason).Select(item => item.ToString()));
        Assert.DoesNotContain(PublicReport.Create(history, 2, Planned().ReleaseAttemptReason(history.Attempts[1]).ReleaseAttemptReason(history.Attempts[2])).Withheld,
            item => item.Part == WithheldPart.AttemptReason);
        Assert.DoesNotContain(PublicReport.Create(StudyHistory.Create(history.Primary.Record), 1, Planned()).Withheld, item => item.Part == WithheldPart.OtherAttempts);
    }

    [Fact]
    public void ThePageSaysThatALaterAttemptIsNotIndependent()
    {
        var history = History();
        Assert.Contains("This is attempt 1 of 3 at the same rows. It is the first run of the study.", Line(PublicReport.Create(history, 1, Planned())), StringComparison.Ordinal);
        var report = PublicReport.Create(history, 3, Exploratory());
        Assert.Contains("This is attempt 3 of 3 at the same rows. It is a later analysis of the data of the first run, so it is not independent evidence.",
            Line(report), StringComparison.Ordinal);
        var tables = report.ToContent(ContentOptions.Default).Blocks.OfType<TableBlock>().ToArray();
        var attempts = tables.Single(table => table.Rows[0].Any(cell => cell.ToString() == "First run"));
        Assert.Equal(["2", "1", "task-success-v2", "4102", "Planned", "Unsuccessful", ""], attempts.Rows[1].Select(cell => cell.ToString()));
        Assert.Equal(["3", "2", "task-success-v1", "4103", "Exploratory", "Partial", ""], attempts.Rows[2].Select(cell => cell.ToString()));
        Assert.Contains(tables, table => table.Rows.Any(row => string.Join('|', row.Select(cell => cell.ToString())) ==
            "2|Method|nuts|settings.priorStandardDeviation|1|2"));

        var first = OriginalRun();
        var again = Finish(Plan().Bind(Data(Original, "original"), ReanalysisTests.Reanalyze(first, 4102)));
        Assert.Contains("Every attempt has the same plan.", PublicReport.Create(StudyHistory.Create(first, again), 1, Planned()).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnIndependentStudyStaysApartFromALaterAnalysisOfIt()
    {
        var history = ReplicationHistory();
        var first = PublicReport.Create(history, 1, Exploratory());
        Assert.Equal(("original", "original"), (first.Parent!.StudyId, first.Attempt!.ReplicatedStudyId));
        Assert.DoesNotContain("The first run replicates", Line(first), StringComparison.Ordinal);

        // The later analysis compares nothing with the original study, so only the list names that study.
        var again = PublicReport.Create(history, 2, Planned());
        Assert.Null(again.Parent);
        Assert.Equal(["original", null], again.Attempts.Select(attempt => attempt.ReplicatedStudyId));
        Assert.Contains("The first run replicates the study 'original'", Line(again), StringComparison.Ordinal);
    }

    [Fact]
    public void AnExploratoryAttemptIsNotPlanned()
    {
        var history = History();
        Assert.Contains("this attempt is exploratory", Assert.Throws<ArgumentException>("disclosure", () => PublicReport.Create(history, 3, Planned())).Message,
            StringComparison.Ordinal);

        // The authors can be more careful than the record. The list then agrees with them.
        var report = PublicReport.Create(history, 2, Exploratory());
        Assert.Equal([null, AnalysisKind.Exploratory, AnalysisKind.Exploratory], report.Attempts.Select(attempt => attempt.Kind));
        Assert.Equal(AnalysisKind.Planned, PublicReport.Create(history, 1, Planned()).Attempts[1].Kind);
    }

    [Fact]
    public void ALaterAnalysisNeedsItsHistory()
    {
        var record = History().Attempts[1].Record;
        Assert.Contains("Give the StudyHistory", Assert.Throws<ArgumentException>("record", () => PublicReport.Create(record, Planned())).Message, StringComparison.Ordinal);
        var replay = Finish(record.Plan.Bind(Data(Original, "original"), RunRequest.Replay(record)));
        Assert.Contains("Report the analysis that it repeats", Assert.Throws<ArgumentException>("record", () => PublicReport.Create(replay, Planned())).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheChoicesMustFitTheHistory()
    {
        var history = History();
        Assert.Throws<ArgumentNullException>("history", () => PublicReport.Create(null!, 1, Planned()));
        Assert.Throws<ArgumentNullException>("disclosure", () => PublicReport.Create(history, 1, null!));
        Assert.Throws<ArgumentOutOfRangeException>("number", () => PublicReport.Create(history, 0, Planned()));
        Assert.Throws<ArgumentOutOfRangeException>("number", () => PublicReport.Create(history, 4, Planned()));
        Assert.Throws<ArgumentException>("attempt", () => Planned().ReleaseAttemptReason(history.Primary));
        Assert.Throws<ArgumentNullException>("attempt", () => Planned().ReleaseAttemptReason(null!));
        var absent = Planned().ReleaseAttemptReason(history.Attempts[1]).ReleaseAttemptReason(history.Attempts[2]);
        var shorter = StudyHistory.Create(history.Primary.Record, history.Attempts[1].Record);
        Assert.StartsWith("The report has no attempt 3.", Assert.Throws<ArgumentException>("disclosure", () => PublicReport.Create(shorter, 1, absent)).Message, StringComparison.Ordinal);
        Assert.StartsWith("The report has no attempt 2.",
            Assert.Throws<ArgumentException>("disclosure", () => PublicReport.Create(history.Primary.Record, absent)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReasonIsReleasedOnlyWithTheTextThatTheAuthorsChose()
    {
        // The two attempts differ only in their reasons, so their order in the history is that of the caller.
        var first = OriginalRun();
        var (one, two) = (Attempt("The public reason"), Attempt("Pupil o7 left"));
        var history = StudyHistory.Create(first, one, two);
        var swapped = StudyHistory.Create(first, two, one);
        var report = PublicReport.Create(history, 1, Planned().ReleaseAttemptReason(history.Attempts[1]));
        foreach (var disclosure in new[] { report.Disclosure, Load(FileOf(report)).Disclosure })
        {
            Assert.Equal(FileOf(report), FileOf(PublicReport.Create(history, 1, disclosure)));
            var message = Assert.Throws<ArgumentException>("disclosure", () => PublicReport.Create(swapped, 1, disclosure)).Message;
            Assert.StartsWith("Attempt 2 has another reason than the one that the disclosure releases.", message, StringComparison.Ordinal);
            Assert.DoesNotContain("o7", message, StringComparison.Ordinal);
        }

        Assert.Equal([null, null, "The public reason"],
            PublicReport.Create(swapped, 1, Planned().ReleaseAttemptReason(swapped.Attempts[2])).Attempts.Select(attempt => attempt.Reason));

        RunRecord Attempt(string reason) => Finish(Plan().Bind(Data(Original, "original"), Again(first, 4102, AnalysisKind.Planned, reason)));
    }

    [Fact]
    public void ALaterReportKeepsTheIssueThatTheFirstRunCanBeACopy()
    {
        // The first run has the counts of the study that it replicates, so its record says so.
        var history = CopyHistory();
        var report = Load(FileOf(PublicReport.Create(history, 2, Planned())));
        Assert.Equal([RunIssueCode.SuspectedReuse, null], report.Attempts.Select(attempt => attempt.ReuseIssue));
        Assert.Empty(report.Notes);
        Assert.Contains("It has the issue SuspectedReuse. The study has the same counts as the earlier one.", Line(report), StringComparison.Ordinal);
        Assert.DoesNotContain("Other schools", FileOf(report) + report, StringComparison.Ordinal);
        Assert.Null(PublicReport.Create(ReplicationHistory(), 2, Planned()).Attempts[0].ReuseIssue);

        // The attempt of the report must have the issue in its notes. Without a study to replicate, there is nothing to reuse.
        const string Issue = "\"reuse\": \"suspectedReuse\"";
        var first = FileOf(PublicReport.Create(history, 1, Planned()));
        AssertInvalid("InvalidValue", Change(first, Issue, "\"reuse\": \"reuseNotChecked\""));
        AssertInvalid("InvalidValue", Change(first, $"{Issue},", ""));
        var second = FileOf(report);
        AssertInvalid("InvalidValue", Change(second, Issue, "\"reuse\": \"planChanged\""));
        AssertInvalid("InvalidValue", Change(second, "\"replicates\": \"original\",", ""));
    }

    [Fact]
    public void AnAttemptWithOneMethodIsNotPartial()
    {
        var first = OriginalRun();
        var again = Finish(ReanalysisTests.GroupsOnly().Bind(Data(Original, "original"), RunRequest.Reanalyze(first, 1, AnalysisKind.Exploratory, "r")));
        var text = FileOf(PublicReport.Create(StudyHistory.Create(first, again), 1, Planned()));
        _ = Load(Change(text, "\"status\": \"unsuccessful\"", "\"status\": \"succeeded\""));
        AssertInvalid("InvalidValue", Change(text, "\"status\": \"unsuccessful\"", "\"status\": \"partial\""));
    }

    [Fact]
    public void AHashInAReasonIsRefused()
    {
        var first = OriginalRun();
        var request = RunRequest.Reanalyze(first, 4102, AnalysisKind.Planned, $"The file {Hash} came later").WithExpectedGrid(OriginalRequest.ExpectedGrid!);
        var history = StudyHistory.Create(first, Finish(Plan().Bind(Data(Original, "original"), request)));
        _ = PublicReport.Create(history, 1, Planned());
        var disclosure = Planned().ReleaseAttemptReason(history.Attempts[1]);
        var message = Assert.Throws<ArgumentException>("disclosure", () => PublicReport.Create(history, 1, disclosure)).Message;
        Assert.StartsWith("The reason for attempt 2 has a hash.", message, StringComparison.Ordinal);
        var text = FileOf(PublicReport.Create(history, 1, disclosure.AllowHashes()));
        Assert.Equal(text, FileOf(PublicReport.Create(history, 1, Load(text).Disclosure)));

        // The name of the original study is in every report of a replication, so nobody has to release it first.
        var named = Finish(Plan().Bind(Data(Original, Hash), OriginalRequest));
        var replication = Finish(Plan().Bind(Data(Replication), Replicate(named, 9203)));
        var again = Finish(ChangedPlan().Bind(Data(Replication), Again(replication, 9204, AnalysisKind.Planned, "r")));
        Assert.StartsWith("The name of the earlier study has a hash.",
            Assert.Throws<ArgumentException>("disclosure", () => PublicReport.Create(StudyHistory.Create(replication, again), 2, Planned())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileHasTheDocumentedContent()
    {
        using var parsed = JsonDocument.Parse(FileOf(PublicReport.Create(History(), 2, Planned().ReleaseAttemptReason(History().Attempts[1]))));
        Assert.Equal(VersionTwo.ReplaceLineEndings("").Replace("PLAN", PlanText(Plan()), StringComparison.Ordinal)
            .Replace("LATER", PlanText(ChangedPlan()), StringComparison.Ordinal), Compact(parsed));
    }

    [Theory]
    [InlineData("\"version\": 2,", "\"version\": 1,")]
    [InlineData("\"attempt\": 2,", "")]
    [InlineData("\"attempt\": 2,", "\"attempt\": 0,")]
    [InlineData("\"attempt\": 2,", "\"attempt\": 4,")]
    [InlineData("\"attempt\": 2,", "\"attempt\": 1,")]
    [InlineData("\"attempt\": 2,", "\"replay\": true, \"attempt\": 2,")]
    [InlineData("\"follows\": 1,", "")]
    [InlineData("\"follows\": 1,", "\"follows\": 2,")]
    [InlineData("\"follows\": 1,", "\"follows\": 1, \"replicates\": \"another\",")]
    [InlineData("\"follows\": 1,\n      \"kind\": \"planned\",", "\"follows\": 1,")]
    [InlineData("\"follows\": 1,\n      \"kind\": \"planned\",", "\"follows\": 1,\n      \"kind\": \"exploratory\",")]
    [InlineData("\"attempts\": [\n    {", "\"attempts\": [\n    { \"reason\": \"r\",")]
    [InlineData("\"attempts\": [\n    {", "\"attempts\": [\n    { \"replicates\": \"original\",")]
    [InlineData("\"reason\": \"Pupil o7 needs a wider prior\"", "\"reason\": \" \"")]
    [InlineData("\"seed\": \"4102\",\n  \"attempt\"", "\"seed\": \"4109\",\n  \"attempt\"")]
    [InlineData("\"status\": \"unsuccessful\"", "\"status\": \"partial\"")]
    public void AListThatContradictsTheReportIsRefused(string old, string replacement)
    {
        var text = FileOf(PublicReport.Create(History(), 2, Planned().ReleaseAttemptReason(History().Attempts[1])));
        _ = Load(text);
        AssertInvalid("InvalidValue", Change(text, old, replacement));
    }

    [Fact]
    public void AListWithoutAChangeIsRefused()
    {
        // The two attempts have one plan, so only the seeds tell them apart.
        var first = OriginalRun();
        var again = Finish(Plan().Bind(Data(Original, "original"), ReanalysisTests.Reanalyze(first, 4102)));
        var text = FileOf(PublicReport.Create(StudyHistory.Create(first, again), 1, Planned()));
        AssertInvalid("InvalidValue", Change(text, "\"seed\": \"4102\"", "\"seed\": \"4101\""));

        // An empty list has no first run.
        using var parsed = JsonDocument.Parse(text);
        var list = JsonSerializer.Serialize(parsed.RootElement.GetProperty("attempts"), JsonSerializerOptions.Web);
        AssertInvalid("InvalidValue", Change(Compact(parsed), list, "[]"));

        // A plan that is that of the report has no field of its own, so that each report has one file.
        AssertInvalid("InvalidValue", Change(Compact(parsed), "\"seed\":\"4102\",", $"\"seed\":\"4102\",\"plan\":{PlanText(Plan())},"));
    }

    [Fact]
    public void AnotherStudyThanTheOneOfTheReportIsRefused()
    {
        var text = FileOf(PublicReport.Create(ReplicationHistory(), 1, Exploratory()));
        AssertInvalid("InvalidValue", Change(text, "\"replicates\": \"original\"", "\"replicates\": \"another\""));
        text = FileOf(PublicReport.Create(ReplicationHistory(), 2, Planned()));
        _ = Load(Change(text, "\"replicates\": \"original\"", "\"replicates\": \"another\""));
        AssertInvalid("InvalidValue", Change(text, "\"replicates\": \"original\"", "\"replicates\": \"study\""));
    }

    /// <summary>A first run, a planned attempt that failed and an exploratory one after it.</summary>
    internal static StudyHistory History()
    {
        var data = Data(Original, "original");
        var first = OriginalRun();
        var second = ChangedPlan().Bind(data, Again(first, 4102, AnalysisKind.Planned, "Pupil o7 needs a wider prior"));
        var failed = Finish(second, s_environment, [MethodOutcome.Failed(second, Nuts, "No draws for o7")]);
        var third = Plan().Bind(data, Again(failed, 4103, AnalysisKind.Exploratory, "The wider prior gave no draws"));
        return StudyHistory.Create(first, failed, Finish(third, s_environment, [MethodOutcome.Succeeded(third, Nuts, [NutsEffect()])]));
    }

    /// <summary>A replication whose plan was changed after someone saw an outcome, and a later analysis of the same rows.</summary>
    internal static StudyHistory ReplicationHistory()
    {
        var bound = ChangedPlan().Bind(Data(Replication), Replicate(OriginalRun(), 4101).WithPlanChange(PlanChangeKind.ExploratoryAnalysis, "A wider prior"));
        var first = Finish(bound, s_environment,
        [
            MethodOutcome.Succeeded(bound, Wald, [WaldEffect()], MethodValues.Empty.With("iterations", 4).With("converged", true).With("solver", "Newton")),
            MethodOutcome.Blocked(bound, Nuts, "StreamOverlap"),
        ]);
        return StudyHistory.Create(first, Finish(Plan().Bind(Data(Replication), Again(first, 9204, AnalysisKind.Planned, "The first plan"))));
    }

    /// <summary>A replication with the counts of the original study, and a later analysis of the same rows.</summary>
    internal static StudyHistory CopyHistory()
    {
        var first = Finish(Plan().Bind(Data(Original), Replicate(OriginalRun(), 9203, [8, 10, 12], 10)));
        return StudyHistory.Create(first, Finish(Plan().Bind(Data(Original), Again(first, 9204, AnalysisKind.Planned, "Another seed"))));
    }

    private static RunRequest Again(RunRecord earlier, ulong seed, AnalysisKind kind, string reason) =>
        RunRequest.Reanalyze(earlier, seed, kind, reason).WithExpectedGrid(earlier.Request.ExpectedGrid!);

    /// <summary>The page without the breaks between lines.</summary>
    private static string Line(PublicReport report) => string.Join(' ', report.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
