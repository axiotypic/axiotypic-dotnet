// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Content;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;
using static Axiotypic.Statistics.Modeling.RunRecordTests;

namespace Axiotypic.Statistics.Modeling;

public sealed class MethodCodeTests
{
    private const string Source = "https://example.org/analysis";
    private const string FirstRevision = "4f2a9c1e0b7d5a3c8e6f1d2b4a907c5e3f8b6d1a";
    private const string EntryPoint = "dotnet run --file Fit.cs";

    // The plan of the example in the documentation, with the code of its first method. Every later version must still read it.
    private const string CodeField = """
          "code": {
                "source": "https://example.org/analysis",
                "revision": "4f2a9c1e0b7d5a3c8e6f1d2b4a907c5e3f8b6d1a",
                "entryPoint": "dotnet run --file Fit.cs"
              }
        """;

    private static readonly string s_versionFour = CreateFile();

    [Fact]
    public void AMethodKeepsItsCode()
    {
        var code = MethodCode.Create(Source, FirstRevision, EntryPoint);
        Assert.Equal((Source, FirstRevision, EntryPoint), (code.Source, code.Revision, code.EntryPoint));
        Assert.Equal($"'{EntryPoint}' in version '{FirstRevision}' of '{Source}'", code.ToString());
        Assert.Contains("a\\u001Bb", MethodCode.Create("a\u001bb", "1", "f").ToString(), StringComparison.Ordinal);

        var method = MethodSpec.Create("m", "k", 1, "e");
        Assert.Null(method.Code);
        Assert.Same(code, method.WithCode(code).WithSettings(MethodValues.Empty.With("n", 1)).WithUnknownStreams()
            .WithStreams(RandomStreamOperation.BayesianFit, 4).Code);
        var known = method.WithSettings(MethodValues.Empty.With("n", 1)).WithStreams(RandomStreamOperation.BayesianFit, 4).WithCode(code);
        Assert.Equal((true, 1, new PhiloxStreamRange(7, RandomStreamOperation.BayesianFit, 4)),
            (known.IsRandomized, known.Settings.Names.Count, known.FindStreams(7)));
        Assert.Throws<ArgumentNullException>("code", () => method.WithCode(null!));
    }

    [Fact]
    public void CodeNeedsEachPart()
    {
        Assert.Throws<ArgumentException>("source", () => MethodCode.Create(" ", "1", "f"));
        Assert.Throws<ArgumentException>("revision", () => MethodCode.Create("s", "", "f"));
        Assert.Throws<ArgumentException>("entryPoint", () => MethodCode.Create("s", "1", "\ud800"));
        Assert.Throws<ArgumentNullException>("revision", () => MethodCode.Create("s", null!, "f"));
    }

    [Theory]
    [InlineData("https://SECRET@example.org/analysis")]
    [InlineData("https://user:SECRET@example.org/analysis")]
    [InlineData("HTTP://SECRET@example.org/analysis")]
    public void AWebAddressWithAPasswordIsRefused(string source)
    {
        var error = Assert.Throws<ArgumentException>(nameof(source), () => MethodCode.Create(source, "1", "f"));
        Assert.DoesNotContain("SECRET", error.Message, StringComparison.Ordinal);
        var load = Assert.Throws<FormatException>(() => Load(Change(s_versionFour, Source, source)));
        Assert.StartsWith("InvalidValue.", load.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET", load.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git@example.org:group/analysis.git")]
    [InlineData("ssh://git@example.org/group/analysis.git")]
    [InlineData("Example.Analysis")]
    public void AnotherNameOfAPlaceIsAccepted(string source) => Assert.Equal(source, MethodCode.Create(source, "1", "f").Source);

    [Fact]
    public void OnlyAPlanWithCodeNeedsVersionFour()
    {
        Assert.Equal(s_versionFour, Text(WithCode()));
        Assert.Equal(s_versionFour, Text(Load(s_versionFour)));
        Assert.Contains("\"version\": 2,", Text(Plan()), StringComparison.Ordinal);

        // A population is still optional here, and it keeps version 3 without code.
        var target = PopulationTarget.Create("rate", "Census 2025", "visit", PopulationPrediction.ProbabilityPerTrial, new PopulationCell(At(12, "A"), 1));
        Assert.Contains("\"version\": 3,", Text(Plan().WithPopulation(target)), StringComparison.Ordinal);
        var both = Text(WithCode().WithPopulation(target));
        Assert.Contains("\"version\": 4,", both, StringComparison.Ordinal);
        Assert.Equal("rate", Load(both).Population!.Id);
        Assert.Equal(both, Text(Load(both)));
    }

    [Theory]
    [InlineData("UnknownField", "\"version\": 4,\n  \"id\"", "\"version\": 2,\n  \"id\"")]
    [InlineData("MissingField", "\"revision\": \"" + FirstRevision + "\",", "")]
    [InlineData("InvalidValue", "\"revision\": \"" + FirstRevision + "\"", "\"revision\": \" \"")]
    [InlineData("InvalidValue", "\"entryPoint\": \"" + EntryPoint + "\"", "\"entryPoint\": 1")]
    [InlineData("UnknownField", "\"entryPoint\": \"" + EntryPoint + "\"", "\"entryPoint\": \"f\", \"branch\": \"main\"")]
    public void ADamagedFileIsRefused(string word, string old, string replacement) =>
        AssertInvalid(word, Change(s_versionFour, old, replacement));

    [Fact]
    public void AFileWithoutCodeCannotHaveVersionFour() =>
        AssertInvalid("InvalidValue", Change(Text(Plan()), "\"version\": 2,", "\"version\": 4,"));

    [Fact]
    public void AReplayRefusesAnotherVersionOfTheCode()
    {
        var record = Record(WithCode());
        Assert.Empty(record.Plan.Check(Data(Original, "original"), RunRequest.Replay(record)).Issues);
        var issue = Assert.Single(WithCode("b").Check(Data(Original, "original"), RunRequest.Replay(record)).Issues);
        Assert.Equal((RunIssueCode.ReplayPlanChanged, true), (issue.Code, issue.StopsBinding));
        Assert.Contains("code.revision", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACorrectionOfTheCodeIsAnotherAnalysisWithTheSameSeed()
    {
        // Only the version of the code differs, so this is not a replay.
        var record = Record(WithCode());
        var request = RunRequest.Reanalyze(record, 4101, AnalysisKind.Exploratory, "The first version read the wrong column")
            .WithExpectedGrid(OriginalRequest.ExpectedGrid!);
        var again = Reload(Finish(WithCode("b").Bind(Data(Original, "original"), request)));
        var difference = Assert.Single(PlanDifference.Find(again.Request.Reanalyzed!.Plan, again.Plan));
        Assert.Equal((PlanPart.Method, Wald, "code.revision", $"\"{FirstRevision}\"", "\"b\""),
            (difference.Part, difference.Name, difference.Field, difference.Earlier, difference.Later));

        var same = Assert.Single(WithCode().Check(Data(Original, "original"), request).Issues);
        Assert.Equal(RunIssueCode.ReanalysisUnchanged, same.Code);
    }

    [Fact]
    public void AReplicationMustExplainAnotherVersionOfTheCode()
    {
        var record = Record(WithCode());
        var request = ReplicateTests.Replicate(record, 9203);
        var issue = Assert.Single(WithCode("b").Check(Data(Replication, "replication"), request).Issues);
        Assert.Equal(RunIssueCode.PlanChangeUnexplained, issue.Code);

        var explained = request.WithPlanChange(PlanChangeKind.PlannedAmendment, "A faster version");
        Assert.Equal([RunIssueCode.PlanChanged], WithCode("b").Bind(Data(Replication, "replication"), explained).Notes.Select(note => note.Code));
    }

    [Fact]
    public void APublicReportHasTheCode()
    {
        var record = Record(WithCode());
        Assert.Equal(FirstRevision, Reload(record).Plan.Methods[0].Code!.Revision);
        var report = PublicReport.Create(record, Disclosure.Create(AnalysisKind.Planned, "The plan names it.", "Ask the data committee."));
        using var stream = new MemoryStream();
        report.Save(stream);
        stream.Position = 0;
        var loaded = PublicReport.Load(stream);
        Assert.Equal(EntryPoint, loaded.Plan.Methods[0].Code!.EntryPoint);
        foreach (var part in new[] { Source, FirstRevision, EntryPoint, "Nothing here shows that the run used it." })
        {
            Assert.Contains(part, loaded.ToString(), StringComparison.Ordinal);
        }

        var without = PublicReport.Create(Record(Plan()), report.Disclosure).ToString();
        Assert.DoesNotContain("Entry point", without, StringComparison.Ordinal);
    }

    [Fact]
    public void AReportOfOneAttemptShowsTheCodeOfEveryAttempt()
    {
        // The later attempt corrects the code and changes nothing else.
        var first = Record(WithCode());
        var request = RunRequest.Reanalyze(first, 4102, AnalysisKind.Exploratory, "The code had a fault")
            .WithExpectedGrid(first.Request.ExpectedGrid!);
        var history = StudyHistory.Create(first, Finish(WithCode("b").Bind(Data(Original, "original"), request)));
        var difference = Assert.Single(history.Attempts[1].PlanDifferences);
        Assert.Equal((PlanPart.Method, "code.revision", $"\"{FirstRevision}\"", "\"b\""),
            (difference.Part, difference.Field, difference.Earlier, difference.Later));

        foreach (var (number, kind) in new[] { (1, AnalysisKind.Planned), (2, AnalysisKind.Exploratory) })
        {
            using var stream = new MemoryStream();
            PublicReport.Create(history, number, Disclosure.Create(kind, "The plan names it.", "Ask the data committee.")).Save(stream);
            stream.Position = 0;
            var report = PublicReport.Load(stream);
            Assert.Equal([FirstRevision, "b"], report.Attempts.Select(attempt => attempt.Plan.Methods[0].Code!.Revision));
            Assert.Equal(report.Attempts[number - 1].Plan.Methods[0].Code!.Revision, report.Plan.Methods[0].Code!.Revision);

            // One table has the code of the method in this attempt. The other has what the later attempt changed.
            var rows = report.ToContent(ContentOptions.Default).Blocks.OfType<TableBlock>().SelectMany(table => table.Rows)
                .Select(row => string.Join('|', row.Select(cell => cell.ToString()))).ToArray();
            Assert.Contains($"{report.Plan.Methods[0].Id}|{Source}|{report.Plan.Methods[0].Code!.Revision}|{EntryPoint}", rows);
            Assert.Contains($"2|Method|{report.Plan.Methods[0].Id}|code.revision|\"{FirstRevision}\"|\"b\"", rows);
        }
    }

    /// <summary>The plan of the example, with code for its first method.</summary>
    private static AnalysisPlan WithCode(string revision = FirstRevision)
    {
        var plan = Plan();
        return AnalysisPlan.Create(plan.Id, plan.Formula).WithUnit("age", "year").WithSample(plan.Sample!).WithEstimand(plan.Estimands[0])
            .WithMethod(plan.Methods[0].WithCode(MethodCode.Create(Source, revision, EntryPoint))).WithMethod(plan.Methods[1]);
    }

    private static string CreateFile()
    {
        var text = Change(Text(Plan()), "\"version\": 2,\n  \"id\"", "\"version\": 4,\n  \"id\"");
        const string LastSetting = "\"tolerance\": 1E-09\n      }";
        return Change(text, LastSetting, $"{LastSetting},\n    {CodeField.ReplaceLineEndings("\n")}");
    }

    private static RunRecord Record(AnalysisPlan plan) => Finish(plan.Bind(Data(Original, "original"), OriginalRequest));

    private static RunRecord Reload(RunRecord record)
    {
        using var stream = new MemoryStream();
        record.Save(stream);
        stream.Position = 0;
        return RunRecord.Load(stream);
    }

    private static string Change(string text, string old, string replacement)
    {
        Assert.Contains(old, text, StringComparison.Ordinal);
        return text.Replace(old, replacement, StringComparison.Ordinal);
    }

    private static void AssertInvalid(string word, string text) =>
        Assert.StartsWith(word + ".", Assert.Throws<FormatException>(() => Load(text)).Message, StringComparison.Ordinal);

    private static string Text(AnalysisPlan plan)
    {
        using var stream = new MemoryStream();
        plan.Save(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static AnalysisPlan Load(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return AnalysisPlan.Load(stream);
    }
}
