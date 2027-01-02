// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicateTests;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;
using static Axiotypic.Statistics.Modeling.RunRecordTests;

namespace Axiotypic.Statistics.Modeling;

public sealed class PublicReportTests
{
    private const string Code = "https://example.org/analysis, commit 4f2a";
    private const string DataAccess = "Ask the data committee of the example.";
    private const string Hash = "0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789abcdef";

    // The file of the first study, written out by hand. PLAN is the text of study.plan.json, which the plan has in a file of its own.
    private const string VersionOne = """
        {"format":"axiotypic.public-report","version":1,"kind":"planned","registration":"https://example.org/registration",
        "code":"https://example.org/analysis, commit 4f2a","dataAccess":"Ask the data committee of the example.",
        "remarks":["The counts are made up."],
        "study":{"id":"study","revision":"v1","rows":9},"seed":"4101",
        "environment":{"library":"0.25.0","runtime":".NET 11.0.1","operatingSystem":"Ubuntu 24.04.5 LTS","architecture":"x64","vectorBits":256},
        "notes":[],"significantDigits":2,
        "outcomes":[{"method":"wald","status":"succeeded","effects":[{"estimand":"B-A-at-12","kind":"maximumLikelihood",
        "estimate":1.2,"level":0.95,"lower":-0.45,"upper":2.9,"details":[]}],"details":[],"withheldDetails":2},
        {"method":"nuts","status":"failed","effects":[],"details":[],"withheldDetails":1}],
        "plan":PLAN}
        """;

    // The second study under a changed plan, with everything that a report can have.
    private const string VersionOneReplication = """
        {"format":"axiotypic.public-report","version":1,"kind":"exploratory",
        "code":"https://example.org/analysis, commit 4f2a","dataAccess":"Ask the data committee of the example.","remarks":[],
        "study":{"id":"study","revision":"v1","rows":9},"seed":"4101",
        "grid":{"groups":["A","B","C"],"values":[10,12,14],"trialsPerCell":20},
        "parent":{"study":"original","revision":"v1","seed":"4101","startedMethods":["wald","nuts"],"evidence":"Other schools and other pupils",
        "planChange":{"kind":"exploratoryAnalysis","reason":"A wider prior","plan":PLAN}},
        "environment":{"library":"0.25.0","runtime":".NET 11.0.1","operatingSystem":"Ubuntu 24.04.5 LTS","architecture":"x64","vectorBits":256},
        "notes":[{"code":"planChanged"},{"code":"streamOverlap","method":"nuts"}],"significantDigits":17,
        "outcomes":[{"method":"wald","status":"succeeded","effects":[{"estimand":"B-A-at-12","kind":"maximumLikelihood",
        "estimate":1.239,"level":0.95,"lower":-0.452,"upper":2.93,"details":[{"name":"standardError","value":0.863}]}],
        "details":[{"name":"converged","value":true},{"name":"iterations","value":4},{"name":"solver","value":"Newton"}],"withheldDetails":0},
        {"method":"nuts","status":"blocked","reason":"StreamOverlap","effects":[],"details":[],"withheldDetails":0}],
        "plan":LATER}
        """;

    internal static readonly RunEnvironment s_environment = new("0.25.0", ".NET 11.0.1", "Ubuntu 24.04.5 LTS", "x64", 256);

    [Fact]
    public void AReportHasWhatTheRecordSaysAboutTheQuestionAndTheAnswers()
    {
        var record = Private();
        var report = PublicReport.Create(record, Planned());

        // The plan gives the direction, the scale, the units, the targets and the settings, so it must be the same one.
        Assert.Same(record.Plan, report.Plan);
        Assert.Equal((record.StudyId, record.Revision, record.RowCount, record.Request.Seed, record.Status),
            (report.StudyId, report.Revision, report.RowCount, report.Seed, report.Status));
        Assert.Same(record.Environment, report.Environment);
        Assert.False(report.IsReplay);
        Assert.Null(report.Parent);
        Assert.Equal([MethodStatus.Succeeded, MethodStatus.Failed], report.Outcomes.Select(outcome => outcome.Status));
        var effect = Assert.Single(report.Outcomes[0].Effects);
        Assert.Equal((Effect, EstimateKind.MaximumLikelihood, 1.24, 0.95, -0.452, 2.93),
            (effect.EstimandId, effect.Kind, effect.Estimate, effect.Level, effect.Lower, effect.Upper));
        Assert.Equal(record.Outcomes[1].Streams, report.Outcomes[1].Streams);
    }

    [Fact]
    public void NothingPrivateIsInTheFileOrOnThePage()
    {
        // Each text is one that a study or a method can put in a record, and that nobody has released.
        var record = Private();
        var report = PublicReport.Create(record, Planned());
        string[] secrets =
        [
            .. Original.Select(cell => $"\"{cell.Id}\""), "o7", "pupil", "score", "truth", "0.4321", "chain 2 starts at", "-1.5", "rows-v1", "observed-cells-v1",
            OriginalRows[^64..], OriginalCells[^64..], "standardError", "0.863", "trialsPerCell",
        ];
        using var file = new MemoryStream();
        record.Save(file);
        var inRecord = Encoding.UTF8.GetString(file.ToArray());
        Assert.All(["o7", "pupil", "truth", "0.4321", "chain 2 starts at", "-1.5", OriginalRows, OriginalCells, "standardError", "trialsPerCell"],
            secret => Assert.Contains(secret, inRecord, StringComparison.Ordinal));
        foreach (var output in new[] { FileOf(report), report.ToString(), MarkdownContentWriter.Render(report), HtmlContentWriter.Render(report) })
        {
            Assert.All(secrets, secret => Assert.DoesNotContain(secret, output, StringComparison.Ordinal));
        }

        Assert.Null(report.Outcomes[1].Reason);
        Assert.All(report.Outcomes, outcome => Assert.Empty(outcome.Details.Names));
        Assert.Null(report.ExpectedGrid);
    }

    [Fact]
    public void AReportSaysWhatItLeavesOutAndWhatNobodyCanCheck()
    {
        Assert.Equal(
            [
                (WithheldPart.Rows, null), (WithheldPart.Fingerprints, null), (WithheldPart.Digits, null), (WithheldPart.ExpectedGrid, null),
                (WithheldPart.Details, Wald), (WithheldPart.Reason, Nuts), (WithheldPart.Details, Nuts),
            ],
            Items(PublicReport.Create(Private(), Planned())));
        Assert.Equal(
            [
                (WithheldPart.Rows, null), (WithheldPart.Fingerprints, null), (WithheldPart.Digits, null), (WithheldPart.ExpectedGrid, null),
                (WithheldPart.NoteMessages, null), (WithheldPart.Evidence, null), (WithheldPart.PlanChangeReason, null),
                (WithheldPart.Details, Wald), (WithheldPart.Reason, Nuts),
            ],
            Items(PublicReport.Create(Changed(), Exploratory())));

        // Nothing can release these two.
        var full = PublicReport.Create(Changed(), Everything());
        Assert.Equal([(WithheldPart.Rows, null), (WithheldPart.Fingerprints, null), (WithheldPart.NoteMessages, null)], Items(full));

        var withheld = PublicReport.Create(Private(), Planned()).Withheld;
        Assert.Contains("have 3 significant digits here", withheld[2].Message, StringComparison.Ordinal);
        Assert.Equal("Details of 'wald': The record has 2 more values from the method. You cannot use them to judge the estimates.", withheld[4].ToString());
        Assert.StartsWith("Rows: You cannot repeat", withheld[0].ToString(), StringComparison.Ordinal);

        static IEnumerable<(WithheldPart, string?)> Items(PublicReport report) => report.Withheld.Select(item => (item.Part, item.MethodId));
    }

    [Fact]
    public void TheAuthorsCanReleaseEachPartByName()
    {
        var private_ = Private();
        var reason = PublicReport.Create(private_, Planned().ReleaseReason(Nuts));
        Assert.Equal("No start for pupil o7 had a finite density.", reason.Outcomes[1].Reason);
        Assert.Empty(reason.Outcomes[1].Details.Names);

        var details = PublicReport.Create(private_, Planned().ReleaseDetails(Wald, "standardError").WithSignificantDigits(2));
        var effect = Assert.Single(details.Outcomes[0].Effects);
        Assert.Equal("standardError = 0.86", effect.Details.ToString());
        Assert.Equal((1.2, -0.45, 2.9), (effect.Estimate, effect.Lower, effect.Upper));
        Assert.Empty(details.Outcomes[0].Details.Names);
        Assert.Contains("1 more value from the method. You cannot use it", details.Withheld.Single(item => item.MethodId == Wald).Message, StringComparison.Ordinal);

        Assert.Same(private_.Request.ExpectedGrid, PublicReport.Create(private_, Planned().ReleaseExpectedGrid()).ExpectedGrid);

        var changed = Changed();
        var parent = PublicReport.Create(changed, Exploratory()).Parent!;
        Assert.Same(changed.Request.Parent!.Plan, parent.Plan);
        Assert.Equal(("original", "v1", 4101UL, null, PlanChangeKind.ExploratoryAnalysis, null),
            (parent.StudyId, parent.Revision, parent.Seed, parent.Evidence, parent.PlanChangeKind, parent.PlanChangeReason));
        Assert.Equal([Wald, Nuts], parent.StartedMethodIds);
        Assert.Equal("Other schools and other pupils", PublicReport.Create(changed, Exploratory().ReleaseEvidence()).Parent!.Evidence);
        Assert.Equal("A wider prior", PublicReport.Create(changed, Exploratory().ReleasePlanChangeReason()).Parent!.PlanChangeReason);
    }

    [Fact]
    public void AChoiceWithNothingToReleaseHasNoEffect()
    {
        // The same disclosure can serve two studies, and only one of them has a failed method or an earlier run.
        var everything = Planned().ReleaseEvidence().ReleasePlanChangeReason().ReleaseReason(Wald).ReleaseDetails(Nuts, "probabilityAboveZero");
        Assert.Equal(FileOf(PublicReport.Create(Private(), Planned())), FileOf(PublicReport.Create(Private(), everything)));
    }

    [Fact]
    public void ADisclosureMustFitTheRecord()
    {
        var record = Private();
        Check("The plan has no method 'x'.", Planned().ReleaseReason("x"));
        Check("The plan has no method 'x'.", Planned().ReleaseDetails("x", "a"));
        Check("The method 'wald' gave no value 'standarderror'.", Planned().ReleaseDetails(Wald, "standardError", "standarderror"));
        Assert.Throws<ArgumentNullException>("record", () => PublicReport.Create(null!, Planned()));
        Assert.Throws<ArgumentNullException>("disclosure", () => PublicReport.Create(record, null!));

        void Check(string message, Disclosure disclosure) =>
            Assert.StartsWith(message, Assert.Throws<ArgumentException>(nameof(disclosure), () => PublicReport.Create(record, disclosure)).Message,
                StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnalysisThatChangedAfterTheOutcomesIsNotPlanned()
    {
        Assert.Contains("exploratory", Assert.Throws<ArgumentException>("disclosure", () => PublicReport.Create(Changed(), Planned())).Message,
            StringComparison.Ordinal);
        Assert.Contains("is exploratory", PublicReport.Create(Changed(), Exploratory()).ToString(), StringComparison.Ordinal);

        // A change that came before the outcomes can be planned, and an analysis of an unchanged plan can still be exploratory.
        var amended = PublicReport.Create(Changed(PlanChangeKind.PlannedAmendment), Planned());
        Assert.Contains("planned the analysis before anyone saw an outcome", amended.ToString(), StringComparison.Ordinal);
        Assert.Equal(AnalysisKind.Exploratory, PublicReport.Create(Private(), Exploratory()).Disclosure.Kind);
    }

    [Fact]
    public void AHashIsReleasedOnlyIfTheAuthorsAllowOne()
    {
        var bound = Plan().Bind(Data(Original), OriginalRequest);
        var values = Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()], MethodValues.Empty.With("draws", $"sha256:{Hash}")),
            MethodOutcome.Failed(bound, Nuts, $"The file {Hash} is absent."));
        Refuses(values, Planned().ReleaseDetails(Wald, "draws"), "The value 'draws' of 'wald'");
        Refuses(values, Planned().ReleaseReason(Nuts), "The reason of 'nuts'");
        _ = PublicReport.Create(values, Planned());

        // The version of the data is in every report, so nobody has to release it first.
        var version = StudyData.FromFrame("study", Hash, Frame(Original)).WithUnit("age", "year");
        var named = Finish(Plan().Bind(version, OriginalRequest));
        Refuses(named, Planned(), "The version of the data");
        Refuses(Finish(Plan().Bind(Data(Replication, "second"), Replicate(named, 9203))), Planned(), "The version of the earlier data");
        Refuses(Finish(Plan().Bind(Data(Original, Hash), OriginalRequest)), Planned(), "The name of the study");

        // One digit less is not a SHA-256 hash.
        _ = PublicReport.Create(Finish(Plan().Bind(Data(Original, Hash[1..]), OriginalRequest)), Planned());

        static void Refuses(RunRecord record, Disclosure disclosure, string place)
        {
            var message = Assert.Throws<ArgumentException>(nameof(disclosure), () => PublicReport.Create(record, disclosure)).Message;
            Assert.StartsWith($"{place} has a hash.", message, StringComparison.Ordinal);
            Assert.DoesNotContain(Hash[..8], message, StringComparison.Ordinal);
            var report = PublicReport.Create(record, disclosure.AllowHashes());
            Assert.Contains(Hash, FileOf(report), StringComparison.Ordinal);

            // The file does not say that a hash is allowed, but the disclosure of a loaded report must give the same report again.
            Assert.Equal(FileOf(report), FileOf(PublicReport.Create(record, Load(FileOf(report)).Disclosure)));
        }
    }

    [Theory]
    [InlineData(1.2345, 3, 1.23)]
    [InlineData(-1.2355, 3, -1.24)]
    [InlineData(0.00098765, 2, 0.00099)]
    [InlineData(9.996, 3, 10)]
    [InlineData(123456, 1, 100000)]
    [InlineData(-0.0, 3, 0)]
    [InlineData(0.1, 17, 0.1)]
    [InlineData(double.Epsilon, 17, double.Epsilon)]
    [InlineData(1.7976931348623157e308, 17, double.MaxValue)]
    public void ANumberKeepsItsFirstDigits(double value, int digits, double expected)
    {
        var rounded = Disclosure.Round(value, digits);
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(rounded));
        Assert.Equal(rounded, Disclosure.Round(rounded, digits));
    }

    [Fact]
    public void ANumberThatIsTooLargeToRoundIsRefused()
    {
        var bound = Bind(Original);
        var record = Finish(bound, MethodOutcome.Succeeded(bound, Wald,
            [ReportedEffect.Create(Effect, EstimateKind.MaximumLikelihood, 0, 0.95, -1, double.MaxValue)]));
        Assert.Throws<ArgumentException>("disclosure", () => PublicReport.Create(record, Planned()));
        Assert.Equal(double.MaxValue, PublicReport.Create(record, Planned().WithSignificantDigits(17)).Outcomes[0].Effects[0].Upper);
    }

    [Fact]
    public void ADisclosureChecksItsText()
    {
        Assert.Throws<ArgumentException>("code", () => Disclosure.Create(AnalysisKind.Planned, " ", DataAccess));
        Assert.Throws<ArgumentException>("dataAccess", () => Disclosure.Create(AnalysisKind.Planned, Code, ""));
        Assert.Throws<ArgumentOutOfRangeException>("kind", () => Disclosure.Create((AnalysisKind)2, Code, DataAccess));
        Assert.Throws<ArgumentException>("registration", () => Planned().WithRegistration("\ud800"));
        Assert.Throws<ArgumentException>("remark", () => Planned().WithRemark("\t"));
        Assert.Throws<ArgumentOutOfRangeException>("digits", () => Planned().WithSignificantDigits(0));
        Assert.Throws<ArgumentOutOfRangeException>("digits", () => Planned().WithSignificantDigits(18));
        Assert.Throws<ArgumentException>("methodId", () => Planned().ReleaseReason(""));
        Assert.Throws<ArgumentException>("methodId", () => Planned().ReleaseDetails("", "a"));
        Assert.Throws<ArgumentException>("names", () => Planned().ReleaseDetails(Wald, "a", ""));
        Assert.Throws<ArgumentNullException>("names", () => Planned().ReleaseDetails(Wald, null!));

        var disclosure = Planned().WithRemark("one\ntwo").WithRemark("three").WithRegistration("a\u001bb");
        Assert.Equal([@"one\u000Atwo", "three"], disclosure.Remarks);
        Assert.Equal(@"a\u001Bb", disclosure.Registration);
        Assert.Equal((AnalysisKind.Planned, Code, DataAccess, 3), (disclosure.Kind, disclosure.Code, disclosure.DataAccess, disclosure.SignificantDigits));

        // Each method copies, so the first disclosure has none of this.
        var first = Planned();
        _ = first.WithRemark("r").WithSignificantDigits(5).ReleaseReason(Nuts).ReleaseEvidence();
        Assert.Equal((0, 3), (first.Remarks.Count, first.SignificantDigits));
        Assert.Null(PublicReport.Create(Private(), first).Outcomes[1].Reason);
    }

    [Fact]
    public void AFileHasTheDocumentedContent()
    {
        var disclosure = Planned().WithRegistration("https://example.org/registration").WithRemark("The counts are made up.").WithSignificantDigits(2);
        AssertContent(VersionOne, PublicReport.Create(Private(), disclosure));
        AssertContent(VersionOneReplication, PublicReport.Create(Changed(), Everything()));

        static void AssertContent(string expected, PublicReport report)
        {
            var text = FileOf(report);
            using var parsed = JsonDocument.Parse(text);
            Assert.Equal(Fill(expected), Compact(parsed));

            // The file is for people too, and has the same line ends on every system.
            Assert.StartsWith("{\n  \"format\": \"axiotypic.public-report\",\n", text, StringComparison.Ordinal);
            Assert.EndsWith("}\n", text, StringComparison.Ordinal);
            Assert.DoesNotContain('\r', text);
        }
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void ALoadedReportIsTheSameAndCanBeMadeAgain(string name)
    {
        var (create, disclosure) = s_examples[name];
        var report = create(disclosure());
        var text = FileOf(report);
        var loaded = Load(text);
        Assert.Equal(text, FileOf(loaded));
        Assert.Equal(report.ToString(), loaded.ToString());
        Assert.Equal(report.Withheld.Select(item => item.ToString()), loaded.Withheld.Select(item => item.ToString()));
        Assert.Equal(report.Status, loaded.Status);

        // Someone with the record can check the report with nothing but its file.
        Assert.Equal(text, FileOf(create(loaded.Disclosure)));

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.public-report", report.Attempts.Count == 0 ? 1 : 2, null, stream.Length), (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Theory]
    [InlineData("\"estimate\": 1.24", "\"estimate\": 1.25")]
    [InlineData("\"seed\": \"4101\"", "\"seed\": \"4102\"")]
    [InlineData("\"withheldDetails\": 2", "\"withheldDetails\": 1")]
    [InlineData("\"rows\": 9", "\"rows\": 10")]
    [InlineData("\"second\": {\n          \"age\": 12", "\"second\": {\n          \"age\": 10")]
    public void AChangedReportIsNotTheOneThatTheRecordGives(string old, string replacement)
    {
        var record = Private();
        var changed = Change(FileOf(PublicReport.Create(record, Planned())), old, replacement);
        Assert.Equal(changed, FileOf(Load(changed)));
        Assert.NotEqual(changed, FileOf(PublicReport.Create(record, Load(changed).Disclosure)));
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void ThePageHasEverythingThatTheFileHas(string name)
    {
        var (create, disclosure) = s_examples[name];
        var report = create(disclosure());
        var page = report.ToString();
        using var file = JsonDocument.Parse(FileOf(report));
        var missing = Leaves(file.RootElement, "$").Where(leaf => !page.Contains(leaf.Text, StringComparison.OrdinalIgnoreCase)).ToArray();

        // The page says these in other words or not at all, because a file of this version can have only one value there.
        missing = [.. missing.Where(leaf => leaf is not ("significantDigits", "17"))];
        Assert.DoesNotContain(missing, leaf => leaf.Name is not ("format" or "version" or "comparer" or "scheme" or "reference" or "intercept" or
            "allowExtrapolation" or "replay" or "kind" or "family" or "link"));

        static IEnumerable<(string Name, string Text)> Leaves(JsonElement value, string name) => value.ValueKind switch
        {
            JsonValueKind.Object => value.EnumerateObject().SelectMany(field => Leaves(field.Value, field.Name)),
            JsonValueKind.Array => value.EnumerateArray().SelectMany(item => Leaves(item, name)),
            JsonValueKind.Number => [(name, value.GetDouble().ToString(CultureInfo.InvariantCulture))],
            _ => [(name, value.ToString())],
        };
    }

    [Fact]
    public void ThePageSaysWhatTheQuestionAndTheIntervalsMean()
    {
        var bound = Bind(Original);
        var report = PublicReport.Create(Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()]),
            MethodOutcome.Succeeded(bound, Nuts, [NutsEffect()])), Planned());
        var content = report.ToContent(ContentOptions.Default);
        var results = content.Blocks.OfType<TableBlock>().First();
        Assert.Equal([Wald, Effect, "Succeeded", "1.24", "-0.452", "2.93", "0.95", "MaximumLikelihood", ""], results.Rows[0].Select(cell => cell.ToString()));
        Assert.Equal([Nuts, Effect, "Succeeded", "0.917", "-0.604", "2.49", "0.95", "PosteriorMean", ""], results.Rows[1].Select(cell => cell.ToString()));
        var text = report.ToString();
        Assert.Contains("the log odds of the first profile minus the log odds of the second", text, StringComparison.Ordinal);
        Assert.Contains("PosteriorMean: ", text, StringComparison.Ordinal);
        Assert.Contains("credible interval", text, StringComparison.Ordinal);
        Assert.Contains("confidence interval", text, StringComparison.Ordinal);
        Assert.Contains("age = 12 and group = 'B'", text, StringComparison.Ordinal);

        // Only the preview has no limit on the rows of a table.
        var limited = report.ToContent(new ContentOptions { MaxRows = 1 });
        Assert.Equal(new OmittedRows(1, 1), limited.Blocks.OfType<TableBlock>().First().OmittedRows);
        Assert.Throws<ArgumentNullException>("options", () => report.ToContent(null!));
    }

    [Fact]
    public void AReplayIsNotNewEvidence()
    {
        var original = Private();
        var bound = original.Plan.Bind(Data(Original), RunRequest.Replay(original));
        var report = PublicReport.Create(Finish(bound), Planned());
        Assert.True(report.IsReplay);
        Assert.True(Load(FileOf(report)).IsReplay);
        Assert.Contains("It is not new evidence", report.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"kind\": \"planned\"", "\"kind\": \"registered\"", "UnknownType")]
    [InlineData("\"code\": \"", "\"cod\": \"", "UnknownField")]
    [InlineData("\"dataAccess\": \"Ask the data committee of the example.\"", "\"dataAccess\": \" \"", "InvalidValue")]
    [InlineData("\"version\": 1,", "\"version\": 3,", "UnknownVersion")]
    [InlineData("\"version\": 1,", "\"version\": 2,", "InvalidValue")]
    [InlineData("\"notes\": []", "\"notes\": [], \"attempt\": 1", "InvalidValue")]
    [InlineData("axiotypic.public-report", "axiotypic.run-record", "UnknownFormat")]
    [InlineData("\"revision\": \"v1\",", "\"revision\": \"v1\", \"rowFingerprint\": \"rows-v1:0\",", "UnknownField")]
    [InlineData("\"rows\": 9", "\"rows\": 0", "InvalidValue")]
    [InlineData("\"seed\": \"4101\"", "\"seed\": \"04101\"", "InvalidValue")]
    [InlineData("\"notes\": []", "\"notes\": [{\"code\": \"suspectedReuse\"}]", "InvalidValue")]
    [InlineData("\"notes\": []", "\"notes\": [{\"code\": \"missingCell\"}]", "InvalidValue")]
    [InlineData("\"notes\": []", "\"notes\": [], \"replay\": false", "InvalidValue")]
    [InlineData("\"significantDigits\": 3", "\"significantDigits\": 2", "InvalidValue")]
    [InlineData("\"significantDigits\": 3", "\"significantDigits\": 18", "InvalidValue")]
    [InlineData("\"withheldDetails\": 2", "\"withheldDetails\": -1", "InvalidValue")]
    [InlineData("\"withheldDetails\": 2", "\"withheld\": 2", "UnknownField")]
    [InlineData("\"status\": \"failed\"", "\"status\": \"notAttempted\"", "InvalidValue")]
    [InlineData("\"status\": \"succeeded\"", "\"status\": \"succeeded\", \"reason\": \"r\"", "InvalidValue")]
    [InlineData("\"method\": \"nuts\"", "\"method\": \"wald\"", "InvalidReference")]
    [InlineData("\"lower\": -0.452", "\"lower\": 5", "InvalidValue")]
    [InlineData("\"format\": \"axiotypic.analysis-plan\"", "\"format\": \"axiotypic.public-report\"", "UnknownFormat")]
    [InlineData("\"unit\": \"year\"", "\"unit\": \"\"", "InvalidValue")]
    public void ADamagedReportIsRefused(string old, string replacement, string word) =>
        AssertInvalid(word, Change(FileOf(PublicReport.Create(Private(), Planned())), old, replacement));

    [Theory]
    [InlineData("\"kind\": \"exploratory\"", "\"kind\": \"planned\"")]
    [InlineData("\"id\": \"study\"", "\"id\": \"original\"")]
    [InlineData("\"startedMethods\": [\n      \"wald\",", "\"startedMethods\": [\n      \"x\",")]
    [InlineData("\"code\": \"planChanged\"", "\"code\": \"suspectedReuse\"")]
    [InlineData("\"code\": \"streamOverlap\"", "\"code\": \"streamIdentityUnknown\"")]
    [InlineData("\"seed\": \"4101\",\n    \"startedMethods\"", "\"seed\": \"1\",\n    \"startedMethods\"")]
    [InlineData("\"trialsPerCell\": 20", "\"trialsPerCell\": 0")]
    [InlineData("\"values\": [\n      10,", "\"values\": [\n      9, 10,")]
    [InlineData("\"status\": \"blocked\"", "\"status\": \"failed\"")]
    [InlineData("\"id\": \"task-success-v2\"", "\"id\": \"task-success-v1\"")]
    public void AReportThatContradictsItselfIsRefused(string old, string replacement)
    {
        // The last change makes the two plans the same, because the example has no other difference.
        var plan = PlanDifferenceTests.Change(("task-success-v1", "task-success-v2"));
        var text = FileOf(PublicReport.Create(Changed(plan: plan), Everything()));
        _ = Load(text);
        AssertInvalid("InvalidValue", Change(text, old, replacement));
    }

    [Fact]
    public void AReportKeepsToTheLimits()
    {
        var report = PublicReport.Create(Private(), Planned());
        var length = Encoding.UTF8.GetByteCount(FileOf(report));
        _ = Load(FileOf(report), new SavedFileLimits { MaxFileBytes = length });
        var shorter = new SavedFileLimits { MaxFileBytes = length - 1 };
        Assert.StartsWith("LimitExceeded", Assert.Throws<FormatException>(() => Load(FileOf(report), shorter)).Message, StringComparison.Ordinal);
        using var stream = new MemoryStream();
        Assert.Throws<NotSupportedException>(() => report.Save(stream, shorter));
        Assert.Throws<NotSupportedException>(() => report.Save(stream, new SavedFileLimits { MaxDepth = 3 }));
        Assert.Equal(0, stream.Length);
        Assert.Throws<ArgumentNullException>("destination", () => report.Save(null!));
        Assert.Throws<ArgumentNullException>("source", () => PublicReport.Load(null!));
    }

    [Fact]
    public void AReportHasEveryKindOfInputAndAPopulation()
    {
        // The page must show what each input is, and a record has no answer for the population.
        var dose = Modeling.Formula.Continuous<int>("dose", Center.Mean, Scale.SampleStandardDeviation);
        var site = Modeling.Formula.Categorical("site", Coding.Sum(), [1, 2]);
        var formula = Modeling.Formula.Binomial("successes", "trials").On(Modeling.Formula.Intercept + dose + site);
        Profile first = Profile.Empty.With("dose", 2).With("site", 1), second = Profile.Empty.With("dose", 9).With("site", 1);
        var plan = AnalysisPlan.Create("p", formula).WithUnit("dose", "mg").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio("e", second, first).AllowExtrapolation())
            .WithPopulation(PopulationTarget.Create("all", "The register of the example", "pupil", PopulationPrediction.ExpectedSuccesses,
                new PopulationCell(first, 30)))
            .WithMethod(MethodSpec.Create("m", "k", 1, "e").WithUnknownStreams());
        DataFrame frame =
        [
            Series.Create([1, 2, 3, 4], name: "cell"), Series.Create([1, 2, 3, 4], name: "dose"), Series.Create([1, 1, 2, 2], name: "site"),
            Series.Create([2, 3, 3, 4], name: "successes"), Series.Create([9, 9, 9, 9], name: "trials"),
        ];
        var bound = plan.Bind(StudyData.FromFrame("s", "v1", frame).WithUnit("dose", "mg"), RunRequest.Original(1));
        var report = PublicReport.Create(Finish(bound), Planned());
        Assert.Equal([(RunIssueCode.TransformLearned, "dose", null), (RunIssueCode.OutsideObservedRange, "dose", "e")],
            report.Notes.Select(note => (note.Code, note.Column, note.EstimandId)));
        Assert.DoesNotContain(report.Withheld, item => item.Part == WithheldPart.ExpectedGrid);
        var text = Load(FileOf(report)).ToString();
        foreach (var expected in new[]
        {
            "Number (int32). Center: the mean of the study. Divisor: the sample standard deviation of the study.",
            "Category (int32). Levels: 1, 2. Coding: Sum.", "The register of the example", "ExpectedSuccesses", "Unknown streams",
            "The plan has no grid.", "so this report has none", "the answer is an extrapolation",
        })
        {
            Assert.Contains(expected, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ANameCannotChangeATerminal()
    {
        var plan = PlanDifferenceTests.Change(("\"id\": \"wald\"", "\"id\": \"wald\\u001b[2J\""));
        var bound = plan.Bind(Data(Original), OriginalRequest);
        var record = Finish(bound, MethodOutcome.Succeeded(bound, "wald\u001b[2J", [WaldEffect()], MethodValues.Empty.With("a\u001b", "b\u202E")));
        var report = PublicReport.Create(record, Planned().WithRemark("c\u001bd").ReleaseDetails("wald\u001b[2J", "a\u001b"));
        Assert.All([report.ToString(), report.Withheld[^1].ToString(), HtmlContentWriter.Render(report)], text =>
        {
            Assert.DoesNotContain('\u001b', text);
            Assert.DoesNotContain('\u202e', text);
        });
        Assert.Equal(FileOf(report), FileOf(Load(FileOf(report))));
    }

    [Fact]
    public void AReportIsTheSameInEveryCulture()
    {
        var expected = (Page: PublicReport.Create(Private(), Planned()).ToString(), File: FileOf(PublicReport.Create(Private(), Planned())));
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var report = PublicReport.Create(Private(), Planned());
            Assert.Equal(expected, (report.ToString(), FileOf(report)));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    public static TheoryData<string> Examples => [.. s_examples.Keys];

    private static readonly Dictionary<string, (Func<Disclosure, PublicReport> Create, Func<Disclosure> Disclosure)> s_examples = new(StringComparer.Ordinal)
    {
        ["private"] = (choices => PublicReport.Create(Private(), choices), Planned),
        ["every digit"] = (choices => PublicReport.Create(Private(), choices), () => Planned().WithSignificantDigits(17).WithRemark("a").WithRemark("b").WithRegistration("c")),
        ["released"] = (choices => PublicReport.Create(Private(), choices), () => Planned().ReleaseExpectedGrid().ReleaseReason(Nuts).ReleaseDetails(Nuts, "chain 2 starts at").ReleaseDetails(Wald, "score of pupil 7")),
        ["changed plan"] = (choices => PublicReport.Create(Changed(), choices), Exploratory),
        ["everything"] = (choices => PublicReport.Create(Changed(), choices), Everything),
        ["copy"] = (choices => PublicReport.Create(Finish(Plan().Bind(Data(Original), Replicate(OriginalRun(), 9203, [8, 10, 12], 10))), choices), Planned),
        ["unknown streams"] = (choices => PublicReport.Create(Finish(UnknownPlan().Bind(Data(Replication), Replicate(OriginalRun(UnknownPlan()), 9203))), choices), Planned),
        ["first of a history"] = (choices => PublicReport.Create(HistoryReportTests.History(), 1, choices), Planned),
        ["failed attempt"] = (choices => PublicReport.Create(HistoryReportTests.History(), 2, choices), Planned),
        ["last attempt"] = (choices => PublicReport.Create(HistoryReportTests.History(), 3, choices),
            () => Exploratory().WithSignificantDigits(17).ReleaseAttemptReason(HistoryReportTests.History().Attempts[1]).ReleaseAttemptReason(HistoryReportTests.History().Attempts[2])),
        ["replication"] = (choices => PublicReport.Create(HistoryReportTests.ReplicationHistory(), 1, choices), Everything),
        ["replication again"] = (choices => PublicReport.Create(HistoryReportTests.ReplicationHistory(), 2, choices), Planned),
        ["copy again"] = (choices => PublicReport.Create(HistoryReportTests.CopyHistory(), 2, choices), Planned),
        ["only attempt"] = (choices => PublicReport.Create(StudyHistory.Create(Private()), 1, choices), Planned),
    };

    internal static Disclosure Planned() => Disclosure.Create(AnalysisKind.Planned, Code, DataAccess);

    internal static Disclosure Exploratory() => Disclosure.Create(AnalysisKind.Exploratory, Code, DataAccess);

    private static Disclosure Everything() => Exploratory().WithSignificantDigits(17).ReleaseExpectedGrid().ReleaseEvidence().ReleasePlanChangeReason()
        .ReleaseReason(Nuts).ReleaseDetails(Wald, "standardError", "iterations").ReleaseDetails(Wald, "converged", "solver");

    /// <summary>A record in which every part that a method writes itself has something from the study.</summary>
    private static RunRecord Private()
    {
        var bound = Bind(Original);
        return RunRecordTests.Finish(bound, s_environment,
        [
            MethodOutcome.Succeeded(bound, Wald, [WaldEffect()], MethodValues.Empty.With("score of pupil 7", "truth 0.4321")),
            MethodOutcome.Failed(bound, Nuts, "No start for pupil o7 had a finite density.", MethodValues.Empty.With("chain 2 starts at", -1.5)),
        ]);
    }

    /// <summary>The second study under a changed plan, with the seed of the first.</summary>
    private static RunRecord Changed(PlanChangeKind kind = PlanChangeKind.ExploratoryAnalysis, AnalysisPlan? plan = null)
    {
        var bound = (plan ?? ChangedPlan()).Bind(Data(Replication), Replicate(OriginalRun(), 4101).WithPlanChange(kind, "A wider prior"));
        return RunRecordTests.Finish(bound, s_environment,
        [
            MethodOutcome.Succeeded(bound, Wald, [WaldEffect()], MethodValues.Empty.With("iterations", 4).With("converged", true).With("solver", "Newton")),
            MethodOutcome.Blocked(bound, Nuts, "StreamOverlap"),
        ]);
    }

    private static string Fill(string expected) => expected.ReplaceLineEndings("")
        .Replace("PLAN", PlanText(Plan()), StringComparison.Ordinal).Replace("LATER", PlanText(ChangedPlan()), StringComparison.Ordinal);

    // The tests of a saved plan compare this text with study.plan.json.
    internal static string PlanText(AnalysisPlan plan)
    {
        using var stream = new MemoryStream();
        plan.Save(stream);
        using var parsed = JsonDocument.Parse(stream.ToArray());
        return Compact(parsed);
    }

    internal static string Compact(JsonDocument document) => JsonSerializer.Serialize(document, JsonSerializerOptions.Web);

    internal static string Change(string text, string old, string replacement)
    {
        var parts = text.Split(old, 2);
        Assert.Equal(2, parts.Length);
        return string.Join(replacement, parts);
    }

    internal static void AssertInvalid(string word, string text) =>
        Assert.StartsWith(word, Assert.Throws<FormatException>(() => Load(text)).Message, StringComparison.Ordinal);

    internal static string FileOf(PublicReport report)
    {
        using var stream = new MemoryStream();
        report.Save(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    internal static PublicReport Load(string text, SavedFileLimits? limits = null)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return PublicReport.Load(stream, limits);
    }
}
