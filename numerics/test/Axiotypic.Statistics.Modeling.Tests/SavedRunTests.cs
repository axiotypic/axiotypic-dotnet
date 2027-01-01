// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;
using static Axiotypic.Statistics.Modeling.RunRecordTests;

namespace Axiotypic.Statistics.Modeling;

public sealed class SavedRunTests
{
    // The content of a file of version 1, written out by hand. The plan is in an array of its own.
    private const string VersionOne = """
        {"format":"axiotypic.run-record","version":1,"plan":{"array":"plan"},
        "study":{"id":"study","revision":"v1","rows":9,
        "rowFingerprint":"rows-v1:883fb4c2f286dd7d67b5434f1fc83e5189baa75fec5c4f0202a0fa8875bdc4d2",
        "observedCellFingerprint":"observed-cells-v1:a6988d2a0f8a0c15dba7e06fc35cc064841bf2444714779368ed55daa051df0b"},
        "request":{"seed":"4101","grid":{"groups":["A","B","C"],"values":[8,10,12],"trialsPerCell":10}},
        "environment":{"library":"0.25.0","runtime":".NET 11.0.1","operatingSystem":"Ubuntu 24.04.5 LTS","architecture":"x64","vectorBits":256},
        "notes":[],
        "outcomes":[{"method":"wald","status":"succeeded","effects":[{"estimand":"B-A-at-12","kind":"maximumLikelihood",
        "estimate":1.239,"level":0.95,"lower":-0.452,"upper":2.93,"details":[{"name":"standardError","value":0.863}]}],
        "details":[{"name":"iterations","value":4}]},
        {"method":"nuts","status":"blocked","reason":"StreamOverlap","effects":[],"details":[]}]}
        """;

    // A copy of the first study that says it replicates it, with the same seed. The messages are those of the check.
    private const string VersionOneReplication = """
        {"format":"axiotypic.run-record","version":1,"plan":{"array":"plan"},
        "study":{"id":"study","revision":"v1","rows":9,
        "rowFingerprint":"COPY",
        "observedCellFingerprint":"observed-cells-v1:a6988d2a0f8a0c15dba7e06fc35cc064841bf2444714779368ed55daa051df0b"},
        "request":{"seed":"4101","grid":{"groups":["A","B","C"],"values":[8,10,12],"trialsPerCell":10},
        "parent":{"study":"original","revision":"v1","seed":"4101",
        "rowFingerprint":"rows-v1:883fb4c2f286dd7d67b5434f1fc83e5189baa75fec5c4f0202a0fa8875bdc4d2",
        "observedCellFingerprint":"observed-cells-v1:a6988d2a0f8a0c15dba7e06fc35cc064841bf2444714779368ed55daa051df0b",
        "startedMethods":["wald","nuts"],"evidence":"Other schools and other pupils"}},
        "environment":{"library":"0.25.0","runtime":".NET 11.0.1","operatingSystem":"Ubuntu 24.04.5 LTS","architecture":"x64","vectorBits":256},
        "notes":[{"code":"streamOverlap","message":"OVERLAP","method":"nuts"},
        {"code":"suspectedReuse","message":"REUSE"}],
        "outcomes":[{"method":"wald","status":"canceled","effects":[],"details":[]},
        {"method":"nuts","status":"blocked","reason":"StreamOverlap","effects":[],"details":[]}]}
        """;

    // The second study under a plan with a new name and a wider prior. The file has both plans.
    private const string VersionOneChangedPlan = """
        {"format":"axiotypic.run-record","version":1,"plan":{"array":"plan"},
        "study":{"id":"study","revision":"v1","rows":9,
        "rowFingerprint":"rows-v1:072c5cde2fa1d05c318f1efbe6b6c537e29ee18e410fad3b0c87e92175cfe52e",
        "observedCellFingerprint":"observed-cells-v1:07ff6921c3ab85ddb365a000d6adf23c0463bb3f102dcebb7a9d93d81d1af672"},
        "request":{"seed":"9203","grid":{"groups":["A","B","C"],"values":[10,12,14],"trialsPerCell":20},
        "parent":{"study":"original","revision":"v1","seed":"4101",
        "rowFingerprint":"rows-v1:883fb4c2f286dd7d67b5434f1fc83e5189baa75fec5c4f0202a0fa8875bdc4d2",
        "observedCellFingerprint":"observed-cells-v1:a6988d2a0f8a0c15dba7e06fc35cc064841bf2444714779368ed55daa051df0b",
        "startedMethods":["wald","nuts"],"evidence":"Other schools and other pupils",
        "planChange":{"plan":{"array":"earlierPlan"},"kind":"plannedAmendment","reason":"A wider prior"}}},
        "environment":{"library":"0.25.0","runtime":".NET 11.0.1","operatingSystem":"Ubuntu 24.04.5 LTS","architecture":"x64","vectorBits":256},
        "notes":[{"code":"planChanged","message":"CHANGED"}],
        "outcomes":[{"method":"wald","status":"canceled","effects":[],"details":[]},
        {"method":"nuts","status":"notAttempted","effects":[],"details":[]}]}
        """;

    // The first study again, under the plan with a new name and a wider prior. The program sha256sum gives the hash of original.v1.run.
    private const string VersionTwo = """
        {"format":"axiotypic.run-record","version":2,"plan":{"array":"plan"},
        "study":{"id":"study","revision":"v1","rows":9,
        "rowFingerprint":"rows-v1:883fb4c2f286dd7d67b5434f1fc83e5189baa75fec5c4f0202a0fa8875bdc4d2",
        "observedCellFingerprint":"observed-cells-v1:a6988d2a0f8a0c15dba7e06fc35cc064841bf2444714779368ed55daa051df0b"},
        "request":{"seed":"4102","grid":{"groups":["A","B","C"],"values":[8,10,12],"trialsPerCell":10},
        "reanalysis":{"runFingerprint":"run-v1:b2d7159081bbc6cdac7fec7640c0268487d401d1458c2d562964e00a629eab42","seed":"4101",
        "rowFingerprint":"rows-v1:883fb4c2f286dd7d67b5434f1fc83e5189baa75fec5c4f0202a0fa8875bdc4d2",
        "plan":{"array":"earlierPlan"},"kind":"exploratory","reason":"The sampler did not run"}},
        "environment":{"library":"0.25.0","runtime":".NET 11.0.1","operatingSystem":"Ubuntu 24.04.5 LTS","architecture":"x64","vectorBits":256},
        "notes":[],
        "outcomes":[{"method":"wald","status":"canceled","effects":[],"details":[]},
        {"method":"nuts","status":"failed","reason":"No start had a finite density.","effects":[],"details":[]}]}
        """;

    private static readonly string s_reanalysis = VersionTwo.ReplaceLineEndings("");

    private static readonly string s_changedPlan = VersionOneChangedPlan.ReplaceLineEndings("").Replace("CHANGED",
        "The plan differs from that of 'original', which the study replicates. Find out whether the two still answer the same question before you " +
        "compare them. The differences: id: changed from \\\"task-success-v1\\\" to \\\"task-success-v2\\\"; " +
        "method 'nuts', settings.priorStandardDeviation: changed from 1 to 2.", StringComparison.Ordinal);

    private static readonly string s_versionOne = VersionOne.ReplaceLineEndings("");

    private static readonly string s_replication = VersionOneReplication.ReplaceLineEndings("")
        .Replace("COPY", CopyRows, StringComparison.Ordinal)
        .Replace("OVERLAP", "The method \u0027nuts\u0027 would draw some of the same random numbers as \u0027nuts\u0027 did for " +
            "\u0027original\u0027, because both have the seed 4101. Use another seed.", StringComparison.Ordinal)
        .Replace("REUSE", "The study has the same counts as \u0027original\u0027, which it replicates. It can be a copy, or the counts can be " +
            "equal by chance. Find out which before you compare the two as independent studies.", StringComparison.Ordinal);

    // Python's hashlib gives this for the first study in reverse, with the keys x0 to x8.
    private const string CopyRows = "rows-v1:8e1047f683ae22009bf10efa5d7cc0f4830f37f6b841db71b3714c469cc62f8d";

    [Fact]
    public void VersionOneKeepsDirectionControlsInSavedReasons()
    {
        const string Reason = "left\u202Eright";
        var direction = Load(Build(s_versionOne.Replace("Ubuntu", @"left\u202Eright", StringComparison.Ordinal)));
        var literal = Load(Build(s_versionOne.Replace("Ubuntu", @"left\\u202Eright", StringComparison.Ordinal)));
        Assert.False(ReplayComparison.Compare(direction, literal).IsSameEnvironment);
        Assert.Equal(direction.Environment.ToString(), literal.Environment.ToString());
        var failed = Load(Build(s_versionOne.Replace("StreamOverlap", @"left\u202Eright", StringComparison.Ordinal)));
        Assert.Equal(Reason, failed.Outcomes[1].Reason);
        var changed = Load(BuildChanged(s_changedPlan.Replace("A wider prior", @"left\u202Eright", StringComparison.Ordinal)));
        Assert.Equal(Reason, changed.Request.Parent!.PlanChange!.Reason);
        Assert.Empty(PlanDifference.Find(Changed().Plan, changed.Plan));
        foreach (var record in new[] { failed, changed })
        {
            var again = Load(Bytes(record));
            Assert.Equal(record.Outcomes.Select(item => item.Reason), again.Outcomes.Select(item => item.Reason));
            Assert.Equal(record.Request.Parent?.PlanChange?.Reason, again.Request.Parent?.PlanChange?.Reason);
            Assert.Equal(ReplayResult.Inconclusive, ReplayComparison.Compare(record, again).Result);
        }
    }

    [Fact]
    public void AFileHasTheDocumentedContent()
    {
        var bytes = Bytes(Example());
        Assert.Equal(s_versionOne, Content(bytes));

        // Every later version of the library must still read the file in the repository, which has these bytes.
        Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "original.v1.run")), bytes);
        Assert.Equal(SavedTrainingData.Derived, Open(bytes).TrainingData);
    }

    [Theory]
    [InlineData("original.v1.run", 1)]
    [InlineData("changed-plan.v1.run", 1)]
    [InlineData("reanalysis.v2.run", 2)]
    public void AFileSaysThatItHoldsARun(string name, int version)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, name));
        var info = SavedFileInfo.Read(file);
        Assert.Equal(("axiotypic.run-record", version, SavedTrainingData.Derived, file.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Theory]
    [InlineData("study.plan.json")]
    [InlineData("original.v1.run")]
    public void AProgramCanChooseTheLoader(string name)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, name));
        Assert.Equal("task-success-v1", LoadPlan(file).Id);

        using var schema = new MemoryStream();
        Plan().Bind(Data(Original), OriginalRequest).Specification.Design.Schema.Save(schema);
        schema.Position = 0;
        Assert.Throws<NotSupportedException>(() => LoadPlan(schema));

        // The example in docs/saved-files.md.
        static AnalysisPlan LoadPlan(Stream file)
        {
            var info = SavedFileInfo.Read(file);
            file.Position = 0; // Go back to the start, because Read has moved past the manifest.
            return info.Format switch
            {
                "axiotypic.analysis-plan" => AnalysisPlan.Load(file),
                "axiotypic.run-record" => RunRecord.Load(file).Plan,
                _ => throw new NotSupportedException("The file holds neither a plan nor a run record."),
            };
        }
    }

    [Fact]
    public void AReplicationHasTheDocumentedContent()
    {
        var bytes = Bytes(Copy());
        Assert.Equal(s_replication, Content(bytes));
        Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "replication.v1.run")), bytes);
    }

    [Fact]
    public void ALoadedReplicationKnowsTheEarlierRun()
    {
        var record = Load(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "replication.v1.run")));
        var parent = record.Request.Parent!;
        Assert.Equal(("original", "v1", 4101UL, "Other schools and other pupils"), (parent.StudyId, parent.Revision, parent.Seed, parent.Evidence));
        Assert.Equal((OriginalRows, OriginalCells), (parent.RowFingerprint, parent.ObservedCellFingerprint));
        Assert.Equal([new PhiloxStreamRange(4101, RandomStreamOperation.BayesianFit, 4)], parent.Streams);
        Assert.Equal([(RunIssueCode.StreamOverlap, IssueScope.Method, true, Nuts), (RunIssueCode.SuspectedReuse, IssueScope.Comparison, true, null)],
            record.Notes.Select(note => (note.Code, note.Scope, note.IsBlocking, note.MethodId)));

        // The saved request makes the same check again.
        var again = record.Plan.Check(Data(CopyCells), record.Request);
        Assert.Equal(record.Notes.Select(note => note.ToString()), again.Issues.Select(note => note.ToString()));
    }

    [Fact]
    public void ALoadedReplicationKnowsWhichStreamsAreUnknown()
    {
        var plan = ReplicateTests.UnknownPlan();
        var original = ReplicateTests.OriginalRun(plan);
        var bound = plan.Bind(Data(Replication), ReplicateTests.Replicate(original, 9203));
        var bytes = Bytes(Finish(bound, MethodOutcome.Canceled(bound, Wald), MethodOutcome.Blocked(bound, Nuts, "r")));
        var record = Load(bytes);
        Assert.Equal(bytes, Bytes(record));
        Assert.Equal([(RunIssueCode.StreamIdentityUnknown, IssueScope.Method, true, Nuts)],
            record.Notes.Select(note => (note.Code, note.Scope, note.IsBlocking, note.MethodId)));
        Assert.Equal(record.Notes.Select(note => note.ToString()),
            record.Plan.Check(Data(Replication), record.Request).Issues.Select(note => note.ToString()));

        // The file must have the note, with this code, and the method cannot have run.
        var content = Content(bytes);
        foreach (var (old, replacement) in new[]
        {
            ("streamIdentityUnknown", "streamOverlap"), ("\"status\":\"blocked\",\"reason\":\"r\"", "\"status\":\"canceled\""),
        })
        {
            Assert.Contains(old, content, StringComparison.Ordinal);
            AssertInvalid("InvalidValue", Build(content.Replace(old, replacement, StringComparison.Ordinal), PlanText(plan)));
        }

        var start = content.IndexOf("{\"code\"", StringComparison.Ordinal);
        AssertInvalid("InvalidValue", Build(content[..start] + content[content.IndexOf("],\"outcomes\"", StringComparison.Ordinal)..], PlanText(plan)));
    }

    [Fact]
    public void ALoadedReplayMakesTheSameChecksAgain()
    {
        const string end = "\"trialsPerCell\":10}}";
        var content = s_versionOne.Replace(end, "\"trialsPerCell\":10},\"replay\":true}", StringComparison.Ordinal);
        Assert.NotEqual(content, s_versionOne);
        var record = Load(Build(content));
        Assert.Equal(content, Content(Bytes(record)));
        Assert.True(record.Request.IsReplay);
        Assert.Empty(Plan().Check(Data(Original), record.Request).Issues);
        Assert.Equal([RunIssueCode.ReplayRowsChanged], record.Plan.Check(Data(CopyCells), record.Request).Issues.Select(issue => issue.Code));
        Assert.Equal([RunIssueCode.ReplayStudyChanged], record.Plan.Check(Data(Original, "x"), record.Request).Issues.Select(issue => issue.Code));

        // A run that is not a replay has no field.
        AssertInvalid("InvalidValue", Build(content.Replace("\"replay\":true", "\"replay\":false", StringComparison.Ordinal)));
        AssertInvalid("InvalidValue", Build(content.Replace("\"replay\":true", "\"replay\":1", StringComparison.Ordinal)));
    }

    [Fact]
    public void AReplayChecksTheRowCountAndBothFingerprints()
    {
        Check(Plan(), OriginalRequest, OriginalCells, ReplicationCells);
        Check(ReplayTests.WithoutAGrid(), RunRequest.Original(1), "\"rows\":9", "\"rows\":8");

        static void Check(AnalysisPlan plan, RunRequest request, string old, string replacement)
        {
            var data = Data(Original);
            var original = Finish(plan.Bind(data, request));
            // The file alone cannot show that this value disagrees with the rows.
            var content = Content(Bytes(original)).Replace(old, replacement, StringComparison.Ordinal);
            var changed = Load(Build(content, PlanText(plan)));
            var issue = Assert.Single(plan.Check(data, RunRequest.Replay(changed)).Issues);
            Assert.Equal(RunIssueCode.ReplayRowsChanged, issue.Code);
            Assert.Throws<ArgumentException>("replay", () => ReplayComparison.Compare(original, changed));
        }
    }

    [Fact]
    public void ALoadedRecordKeepsTheSystemThatMadeIt()
    {
        // The words of a later system can be new to this version.
        var content = s_versionOne.Replace("\"x64\"", "\"later\"", StringComparison.Ordinal).Replace("\"vectorBits\":256", "\"vectorBits\":1024", StringComparison.Ordinal)
            .Replace("Ubuntu 24.04.5 LTS", "a\\u001b[31mb", StringComparison.Ordinal);
        Assert.Equal("Axiotypic 0.25.0, .NET 11.0.1, a\\u001B[31mb, later, 1024-bit vectors", Load(Build(content)).Environment.ToString());
        Assert.Equal(s_environment.ToString(), Load(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "original.v1.run"))).Environment.ToString());
    }

    [Theory]
    [InlineData("MissingField", ",\"evidence\":\"Other schools and other pupils\"", "")]
    [InlineData("InvalidValue", "\"evidence\":\"Other schools and other pupils\"", "\"evidence\":\" \"")]
    [InlineData("UnknownField", "\"evidence\"", "\"estimate\":1,\"evidence\"")]
    [InlineData("InvalidValue", "\"study\":\"original\"", "\"study\":\"study\"")]
    [InlineData("InvalidValue", "\"revision\":\"v1\",\"seed\":\"4101\"", "\"revision\":\"v1\",\"seed\":\"x\"")]
    [InlineData("InvalidValue", "\"revision\":\"v1\",\"seed\":\"4101\"", "\"revision\":\"v1\",\"seed\":\"4102\"")]
    [InlineData("InvalidValue", "[\"wald\",\"nuts\"]", "[]")]
    [InlineData("InvalidValue", "[\"wald\",\"nuts\"]", "[\"wald\"]")]
    [InlineData("InvalidValue", "[\"wald\",\"nuts\"]", "[\"nuts\",\"nuts\"]")]
    [InlineData("InvalidValue", "[\"wald\",\"nuts\"]", "[\"nuts\",\"wald\"]")]
    [InlineData("InvalidValue", "[\"wald\",\"nuts\"]", "[\"nuts\",\"other\"]")]
    [InlineData("InvalidValue", "\"code\":\"streamOverlap\"", "\"code\":\"streamIdentityUnknown\"")]
    [InlineData("InvalidValue", OriginalRows + "\",\"observed", CopyRows + "\",\"observed", OriginalCells + "\",\"started", ReplicationCells + "\",\"started")]
    [InlineData("InvalidValue", OriginalCells + "\",\"started", ReplicationCells + "\",\"started")]
    [InlineData("InvalidValue", ",\"observedCellFingerprint\":\"" + OriginalCells + "\",\"started", ",\"started")]
    [InlineData("InvalidValue", "\"method\":\"nuts\"}", "\"method\":\"wald\"}")]
    [InlineData("InvalidValue", ",\"method\":\"nuts\"}", "}")]
    [InlineData("InvalidValue", "\"code\":\"suspectedReuse\"", "\"code\":\"reuseNotChecked\"")]
    [InlineData("InvalidValue", "\"code\":\"suspectedReuse\"", "\"code\":\"planChanged\"")]
    [InlineData("InvalidValue", "{\"code\":\"suspectedReuse\"", "{\"code\":\"suspectedReuse\",\"message\":\"m\"},{\"code\":\"suspectedReuse\"")]
    [InlineData("InvalidValue", "{\"code\":\"suspectedReuse\"", "{\"code\":\"suspectedReuse\",\"column\":\"age\"")]
    [InlineData("InvalidValue", "\"status\":\"blocked\",\"reason\":\"StreamOverlap\"", "\"status\":\"failed\",\"reason\":\"r\"")]
    public void AnEarlierRunThatDoesNotFitIsRefused(string word, string old, string replacement, string? secondOld = null, string secondReplacement = "")
    {
        ArgumentNullException.ThrowIfNull(old);
        Assert.Contains(old, s_replication, StringComparison.Ordinal);
        var content = s_replication.Replace(old, replacement, StringComparison.Ordinal);
        AssertInvalid(word, Build(secondOld is null ? content : content.Replace(secondOld, secondReplacement, StringComparison.Ordinal)));
    }

    [Fact]
    public void ARecordWithAChangedPlanHasBothPlans()
    {
        var bytes = Bytes(Changed());
        Assert.Equal(s_changedPlan, Content(bytes));
        Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "changed-plan.v1.run")), bytes);
        Assert.Equal(bytes, BuildChanged(s_changedPlan));

        var record = Load(bytes);
        var parent = record.Request.Parent!;
        Assert.Equal(("task-success-v2", "task-success-v1"), (record.Plan.Id, parent.Plan.Id));
        Assert.Equal((PlanChangeKind.PlannedAmendment, "A wider prior"), (parent.PlanChange!.Kind, parent.PlanChange.Reason));
        Assert.Equal(["\"task-success-v2\"", "2"], PlanDifference.Find(parent.Plan, record.Plan).Select(difference => difference.Later));

        // The saved request makes the same check again.
        var again = record.Plan.Check(Data(Replication), record.Request);
        Assert.Equal(record.Notes.Select(note => note.ToString()), again.Issues.Select(note => note.ToString()));
    }

    [Theory]
    [InlineData("UnknownType", "\"plannedAmendment\"", "\"other\"")]
    [InlineData("InvalidValue", "\"reason\":\"A wider prior\"", "\"reason\":\" \"")]
    [InlineData("MissingField", ",\"reason\":\"A wider prior\"", "")]
    [InlineData("UnknownField", "\"kind\":\"plannedAmendment\"", "\"kind\":\"plannedAmendment\",\"date\":1")]
    [InlineData("InvalidValue", "\"code\":\"planChanged\"", "\"code\":\"planUnchanged\"")]
    [InlineData("InvalidValue", "\"code\":\"planChanged\"", "\"code\":\"planChangeUnexplained\"")]
    [InlineData("InvalidValue", "\"code\":\"planChanged\"", "\"code\":\"suspectedReuse\"")]
    [InlineData("InvalidValue", "{\"code\":\"planChanged\"", "{\"code\":\"planChanged\",\"message\":\"m\"},{\"code\":\"planChanged\"")]
    [InlineData("InvalidValue", "{\"code\":\"planChanged\"", "{\"code\":\"reuseNotChecked\",\"message\":\"m\"},{\"code\":\"planChanged\"")]
    public void AChangeOfPlanThatDoesNotFitIsRefused(string word, string old, string replacement)
    {
        ArgumentNullException.ThrowIfNull(old);
        Assert.Contains(old, s_changedPlan, StringComparison.Ordinal);
        AssertInvalid(word, BuildChanged(s_changedPlan.Replace(old, replacement, StringComparison.Ordinal)));
    }

    [Fact]
    public void ARecordNeedsAnEarlierPlanThatCouldHaveRunAndDiffers()
    {
        // The plan of the record itself, one with no methods, one with no unit, one that calls the sampler not random, with no note about that, and no plan at all.
        var noNotes = s_changedPlan[..s_changedPlan.IndexOf("{\"code\"", StringComparison.Ordinal)] + s_changedPlan[s_changedPlan.IndexOf("],\"outcomes\"", StringComparison.Ordinal)..];
        AssertInvalid("InvalidValue", BuildChanged(noNotes, PlanText(ReplicateTests.ChangedPlan())));
        AssertInvalid("InvalidValue", BuildChanged(s_changedPlan, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "study.plan.v1.json"))));
        AssertInvalid("InvalidValue", BuildChanged(s_changedPlan, Encoding.UTF8.GetBytes(ChangePlan("\"units\": [", "  ],\n  \"sample\"", "\"units\": [\n"))));
        AssertInvalid("InvalidValue", BuildChanged(s_changedPlan, Encoding.UTF8.GetBytes(ChangePlan(",\n      \"streams\"", "\n    }\n  ]", ""))));
        AssertInvalid("InvalidJson", BuildChanged(s_changedPlan, "{"u8.ToArray()));

        // Without the earlier plan, the note about a change has nothing to refer to.
        var start = s_changedPlan.IndexOf(",\"planChange\"", StringComparison.Ordinal);
        var end = s_changedPlan.IndexOf("}},\"environment\"", StringComparison.Ordinal);
        AssertInvalid("InvalidValue", Build(s_changedPlan[..start] + s_changedPlan[end..], PlanText(ReplicateTests.ChangedPlan())));
    }

    [Fact]
    public void AReanalysisHasTheDocumentedContent()
    {
        var bytes = Bytes(Again());
        Assert.Equal(s_reanalysis, Content(bytes));
        Assert.Equal(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "reanalysis.v2.run")), bytes);
        Assert.Equal(bytes, BuildAgain(s_reanalysis));

        var record = Load(bytes);
        var earlier = record.Request.Reanalyzed!;
        Assert.Equal(("study", "v1", 4101UL, AnalysisKind.Exploratory, "The sampler did not run"),
            (earlier.StudyId, earlier.Revision, earlier.Seed, earlier.Kind, earlier.Reason));
        Assert.Equal((Example().ComputeFingerprint(), OriginalRows), (earlier.RunFingerprint, earlier.RowFingerprint));
        Assert.Equal(["\"task-success-v2\"", "2"], PlanDifference.Find(earlier.Plan, record.Plan).Select(difference => difference.Later));

        // The saved request makes the same checks again.
        Assert.Empty(record.Plan.Check(Data(Original), record.Request).Issues);
        Assert.Equal([RunIssueCode.ReanalysisRowsChanged], record.Plan.Check(Data(CopyCells), record.Request).Issues.Select(issue => issue.Code));
        Assert.Equal([RunIssueCode.ReanalysisStudyChanged], record.Plan.Check(Data(Original, "x"), record.Request).Issues.Select(issue => issue.Code));
    }

    [Fact]
    public void AChainHasTheRowsOfTheRunsBeforeTheEarlierOne()
    {
        var record = Chain();
        var bytes = Bytes(record);
        var middle = record.Request.Reanalyzed!;
        const string Kind = "\"kind\":\"planned\",\"reason\":\"The slopes matter\"";
        const string Older = ",\"olderRows\":[{\"plan\":{\"array\":\"olderPlan1\"},\"rowFingerprint\":\"" + OriginalRows + "\"}]";
        var content = Content(bytes);
        Assert.Contains($"\"rowFingerprint\":\"{middle.RowFingerprint}\",\"plan\":{{\"array\":\"earlierPlan\"}},{Kind}{Older}}}", content, StringComparison.Ordinal);
        Assert.Equal(bytes, BuildChain(content));
        Assert.Equal(bytes, Bytes(Load(bytes)));
        Assert.Equal(record.ComputeFingerprint(), Load(bytes).ComputeFingerprint());

        // The plan of the record uses the columns of the older one, so both rows must have one fingerprint.
        AssertInvalid("InvalidValue", BuildChain(Change("\"olderPlan1\"},\"rowFingerprint\":\"rows-v1:8", "\"olderPlan1\"},\"rowFingerprint\":\"rows-v1:9")));
        AssertInvalid("InvalidValue", BuildChain(Change("\"olderPlan1\"},\"rowFingerprint\":\"rows-v1:8", "\"olderPlan1\"},\"rowFingerprint\":\"rows-v2:8")));
        AssertInvalid("UnknownField", BuildChain(Change("{\"plan\":{\"array\":\"olderPlan1\"}", "{\"seed\":1,\"plan\":{\"array\":\"olderPlan1\"}")));
        AssertInvalid("InvalidValue", BuildChain(content, PlanText(ReanalysisTests.GroupsOnly())));
        AssertInvalid("InvalidValue", Build(Change(Older, ",\"olderRows\":[]"), earlierPlan: PlanText(ReanalysisTests.GroupsOnly())));

        string Change(string old, string replacement)
        {
            Assert.Contains(old, content, StringComparison.Ordinal);
            return content.Replace(old, replacement, StringComparison.Ordinal);
        }

        static byte[] BuildChain(string content, byte[]? older = null) =>
            Build(content, earlierPlan: PlanText(ReanalysisTests.GroupsOnly()), olderPlan: older ?? PlanText(Plan()));
    }

    [Fact]
    public void AnotherLayoutOfAFileKeepsTheFingerprintOfTheRecord()
    {
        // A reader ignores a space here. The hash of these bytes is another one, and the record is the same.
        var usual = Build(s_versionOne);
        var spaced = Build(s_versionOne.Replace("\"rows\":9", "\"rows\": 9", StringComparison.Ordinal));
        Assert.NotEqual(usual, spaced);
        var record = Load(spaced);
        Assert.Equal(usual, Bytes(record));
        Assert.Equal(Load(usual).ComputeFingerprint(), record.ComputeFingerprint());
        Assert.Equal($"run-v1:{Convert.ToHexStringLower(SHA256.HashData(usual))}", record.ComputeFingerprint());
        Assert.NotEqual($"run-v1:{Convert.ToHexStringLower(SHA256.HashData(spaced))}", record.ComputeFingerprint());
    }

    [Fact]
    public void ALimitForOneFileDoesNotChangeTheFingerprint()
    {
        // A plan this long needs a higher limit, also to load. The fingerprint takes no limits and must not need them.
        var frame = Frame(Original);
        var plan = Plan().WithEstimand(Estimand.LogOddsRatio(new string('x', 17 << 20), At(12, "C"), At(12, "A")));
        var record = Finish(plan.Bind(StudyData.FromFrame("study", "v1", frame).WithUnit("age", "year"), OriginalRequest));
        Assert.Throws<NotSupportedException>(() => record.Save(Stream.Null));
        Assert.StartsWith("run-v1:", record.ComputeFingerprint(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("InvalidValue", "\"version\":2", "\"version\":1")]
    [InlineData("UnknownVersion", "\"version\":2", "\"version\":3")]
    [InlineData("MissingField", "\"runFingerprint\":\"run-v1:b2d7159081bbc6cdac7fec7640c0268487d401d1458c2d562964e00a629eab42\",", "")]
    [InlineData("InvalidValue", "run-v1:b2", "run-v1:B2")]
    [InlineData("InvalidValue", "run-v1:b2", "rows-v1:b2")]
    [InlineData("InvalidValue", "run-v1:b2", "run-v1:b")]
    [InlineData("InvalidValue", "\"seed\":\"4101\"", "\"seed\":4101")]
    [InlineData("InvalidValue", "\"seed\":\"4101\",\"rowFingerprint\":\"rows-v1:8", "\"seed\":\"4101\",\"rowFingerprint\":\"rows-v1:9")]
    [InlineData("InvalidValue", "\"seed\":\"4101\",\"rowFingerprint\":\"rows-v1:8", "\"seed\":\"4101\",\"rowFingerprint\":\"rows-v2:8")]
    [InlineData("UnknownType", "\"exploratory\"", "\"exploratoryAnalysis\"")]
    [InlineData("InvalidValue", "\"The sampler did not run\"", "\" \"")]
    [InlineData("MissingField", ",\"reason\":\"The sampler did not run\"", "")]
    [InlineData("UnknownField", "\"kind\":\"exploratory\"", "\"kind\":\"exploratory\",\"date\":1")]
    [InlineData("InvalidValue", "\"notes\":[]", "\"notes\":[{\"code\":\"planChanged\",\"message\":\"m\"}]")]
    [InlineData("InvalidValue", "\"notes\":[]", "\"notes\":[{\"code\":\"reanalysisRowsChanged\",\"message\":\"m\"}]")]
    public void AReanalysisThatDoesNotFitIsRefused(string word, string old, string replacement)
    {
        ArgumentNullException.ThrowIfNull(old);
        Assert.Contains(old, s_reanalysis, StringComparison.Ordinal);
        AssertInvalid(word, BuildAgain(s_reanalysis.Replace(old, replacement, StringComparison.Ordinal)));
    }

    [Fact]
    public void AReanalysisNeedsAnEarlierPlanOrAnotherSeed()
    {
        // The earlier plan is in the file only if it differs. Without it, the two seeds must.
        AssertInvalid("InvalidValue", BuildAgain(s_reanalysis, PlanText(ReplicateTests.ChangedPlan())));
        AssertInvalid("InvalidValue", BuildAgain(s_reanalysis, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "study.plan.v1.json"))));
        var same = s_reanalysis.Replace("\"plan\":{\"array\":\"earlierPlan\"},", "", StringComparison.Ordinal);
        Assert.Equal("task-success-v1", Load(Build(same)).Request.Reanalyzed!.Plan.Id);
        AssertInvalid("InvalidValue", Build(same.Replace("4102", "4101", StringComparison.Ordinal)));

        // A run follows an earlier one or it does not, and only the first needs version 2.
        AssertInvalid("InvalidValue", Build(s_versionOne.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal)));
        var start = s_reanalysis.IndexOf(",\"reanalysis\"", StringComparison.Ordinal);
        var link = s_reanalysis[start..s_reanalysis.IndexOf("},\"environment\"", StringComparison.Ordinal)]
            .Replace("\"plan\":{\"array\":\"earlierPlan\"},", "", StringComparison.Ordinal);
        AssertInvalid("InvalidValue", Build(s_replication.Replace("},\"environment\"", link + "},\"environment\"", StringComparison.Ordinal)
            .Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("{\"code\":\"planChanged\",\"message\":\"m\"}")]
    [InlineData("{\"code\":\"streamOverlap\",\"message\":\"m\",\"method\":\"nuts\"}")]
    [InlineData("{\"code\":\"streamIdentityUnknown\",\"message\":\"m\",\"method\":\"nuts\"}")]
    [InlineData("{\"code\":\"suspectedReuse\",\"message\":\"m\"}")]
    [InlineData("{\"code\":\"reuseNotChecked\",\"message\":\"m\"}")]
    public void AFirstAnalysisHasNoNoteAboutAnEarlierRun(string note) =>
        AssertInvalid("InvalidValue", Build(s_versionOne.Replace("\"notes\":[]", $"\"notes\":[{note}]", StringComparison.Ordinal)));

    [Fact]
    public void ThePlanHasTheTextOfItsOwnFile()
    {
        var file = Open(Bytes(Example()));
        using var plan = new MemoryStream();
        Plan().Save(plan);
        Assert.Equal(plan.ToArray(), ((SavedArray<byte>)file.Array(file.Content.Required("plan"))).Values.ToArray());
    }

    [Fact]
    public void ALoadedRecordHasEveryPart()
    {
        var record = Load(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "original.v1.run")));
        Assert.Equal(("study", "v1", 9, 4101UL, RunStatus.Partial),
            (record.StudyId, record.Revision, record.RowCount, record.Request.Seed, record.Status));
        Assert.Equal((OriginalRows, OriginalCells), (record.RowFingerprint, record.ObservedCellFingerprint));
        var grid = record.Request.ExpectedGrid!;
        Assert.Equal(["A", "B", "C"], grid.Groups);
        Assert.Equal([8, 10, 12], grid.Values);
        Assert.Equal(10, grid.TrialsPerCell);
        Assert.Equal([Wald, Nuts], record.Plan.Methods.Select(method => method.Id));
        var effect = record.Effect(Wald, Effect);
        Assert.Equal((EstimateKind.MaximumLikelihood, 1.239, 0.95, -0.452, 2.93, "standardError = 0.863"),
            (effect.Kind, effect.Estimate, effect.Level, effect.Lower, effect.Upper, effect.Details.ToString()));
        Assert.Equal("iterations = 4", record.Outcomes[0].Details.ToString());
        Assert.Equal((MethodStatus.Blocked, "StreamOverlap", null), (record.Outcomes[1].Status, record.Outcomes[1].Reason, record.Outcomes[1].Streams));

        // The saved plan and request can bind the same rows again.
        var again = Finish(record.Plan.Bind(Data(Original), record.Request));
        Assert.Equal((record.RowFingerprint, record.ObservedCellFingerprint), (again.RowFingerprint, again.ObservedCellFingerprint));
    }

    public static TheoryData<string> Examples => [.. s_examples.Keys];

    private static readonly Dictionary<string, Func<RunRecord>> s_examples = new(StringComparer.Ordinal)
    {
        ["partial"] = Example,
        ["nothing ran"] = () => Finish(Bind(Original)),
        ["streams"] = () =>
        {
            var bound = Bind(Replication);
            return Finish(bound, MethodOutcome.Succeeded(bound, Nuts, [NutsEffect()]), MethodOutcome.Canceled(bound, Wald));
        },
        ["notes"] = () => Finish(Plan(Center.Mean, Estimand.LogOddsRatio(Effect, At(16, "B"), At(12, "A")).AllowExtrapolation())
            .Bind(Data(Original), OriginalRequest)),
        ["replication"] = () => Finish(Plan().Bind(Data(Replication), ReplicateTests.Replicate(ReplicateTests.OriginalRun(), 9203))),
        ["copy"] = Copy,
        ["replay"] = () => Finish(Plan().Bind(Data(Original), RunRequest.Replay(Example()))),
        ["replay of a replication"] = () => Finish(ReplicateTests.ChangedPlan().Bind(Data(Replication), RunRequest.Replay(Changed()))),
        ["changed plan"] = Changed,
        ["reanalysis"] = Again,
        ["reanalysis with the same plan"] = () => Finish(Plan().Bind(Data(Original), ReanalysisTests.Reanalyze(Example(), 1))),
        ["reanalysis of a reanalysis"] = () => Finish(ReanalysisTests.GroupsOnly().Bind(Data(Original),
            RunRequest.Reanalyze(Again(), 1, AnalysisKind.Planned, "a\n\ud83d\ude00"))),
        ["reanalysis with older rows"] = Chain,
        ["replay of a reanalysis"] = () => Finish(ReplicateTests.ChangedPlan().Bind(Data(Original), RunRequest.Replay(Again()))),
        ["changed plan with no grid before"] = () =>
        {
            var plan = AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
                .WithEstimand(Plan().Estimands[0]).WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
            var original = Finish(plan.Bind(Data(Original, "original"), RunRequest.Original(1)));
            return Finish(Plan().Bind(Data(Original), ReplicateTests.Replicate(original, 1, [8, 10, 12], 10)
                .WithPlanChange(PlanChangeKind.ExploratoryAnalysis, "a\n\ud83d\ude00")));
        },
        ["replication with no grid"] = () =>
        {
            var plan = AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
                .WithEstimand(Plan().Estimands[0]).WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
            var original = Finish(plan.Bind(Data(Original, "original"), RunRequest.Original(1)));
            return Finish(plan.Bind(Data(Replication), RunRequest.Replicate(original, 1, "a\n\ud83d\ude00")));
        },
        ["no grid"] = () => Finish(AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Plan().Estimands[0]).WithMethod(MethodSpec.Create(Wald, "k", 1, Effect)).Bind(Data(Original), RunRequest.Original(ulong.MaxValue))),
        ["unusual text and numbers"] = () =>
        {
            var bound = Plan().Bind(Data(Original, "\u03b1 \"<\n\ud83d\ude00"), OriginalRequest);
            return Finish(bound, MethodOutcome.Failed(bound, Nuts, "one\r\ntwo\u001b"), MethodOutcome.Succeeded(bound, Wald,
                [ReportedEffect.Create(Effect, EstimateKind.MaximumLikelihood, -0.0, double.BitDecrement(1), -double.MaxValue, double.Epsilon,
                    MethodValues.Empty.With("array", "x").With("b", true).With("name", 0.1 + 0.2))], MethodValues.Empty.With("array", 1)));
        },
        ["an input with a name that arrays use"] = () =>
        {
            var plan = AnalysisPlan.Create("p", Modeling.Formula.Binomial("successes", "trials").On(Modeling.Formula.Intercept +
                Modeling.Formula.Continuous<double>("array"))).WithUnit("array", "1").WithSample(SampleRule.RequireComplete("cell"))
                .WithEstimand(Estimand.LogOddsRatio(Effect, Profile.Empty.With("array", 1d), Profile.Empty.With("array", 0d)))
                .WithMethod(MethodSpec.Create(Wald, "k", 1, Effect));
            var frame = Frame(Original);
            frame.Add(Series.Create(new double[] { 0, 1, 0, 1, 0, 1, 0, 1, 0 }, name: "array"));
            return Finish(plan.Bind(StudyData.FromFrame("s", "v1", frame).WithUnit("array", "1"), RunRequest.Original(0)));
        },
    };

    [Theory]
    [MemberData(nameof(Examples))]
    public void AFileThatIsSavedAgainHasTheSameBytes(string example)
    {
        var record = s_examples[example]();
        var bytes = Bytes(record);
        var loaded = Load(bytes);
        Assert.Equal(bytes, Bytes(loaded));
        Assert.Equal(record.StudyId, loaded.StudyId);
        Assert.Equal((record.Request.Seed, record.Request.IsReplay), (loaded.Request.Seed, loaded.Request.IsReplay));
        Assert.Equal(record.Status, loaded.Status);
        Assert.Equal(record.Notes.Select(Describe), loaded.Notes.Select(Describe));
        Assert.Equal(record.Outcomes.Select(outcome => (outcome.MethodId, outcome.Status, outcome.Reason, outcome.Streams, outcome.Details.ToString())),
            loaded.Outcomes.Select(outcome => (outcome.MethodId, outcome.Status, outcome.Reason, outcome.Streams, outcome.Details.ToString())));
        Assert.Equal(s_environment.ToString(), loaded.Environment.ToString());

        static (RunIssueCode, string, bool, string?, string?, string?, int?) Describe(RunIssue note) =>
            (note.Code, note.Message, note.IsBlocking, note.Column, note.EstimandId, note.MethodId, note.Row);
    }

    [Fact]
    public void TheExampleWithNotesHasBothKinds() =>
        Assert.Equal([RunIssueCode.TransformLearned, RunIssueCode.OutsideObservedRange], s_examples["notes"]().Notes.Select(note => note.Code));

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("de-DE")]
    public void TheCultureDoesNotChangeTheFile(string culture)
    {
        var expected = s_examples.Values.Select(example => Bytes(example())).ToArray();
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(expected, s_examples.Values.Select(example => Bytes(example())));
            Assert.Equal(expected, expected.Select(bytes => Bytes(Load(bytes))));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void AnyChangedByteIsFound()
    {
        var bytes = Bytes(Example());
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] ^= 1;
            Assert.Throws<FormatException>(() => Load(bytes));
            bytes[i] ^= 1;
        }

        for (var length = 0; length < bytes.Length; length++)
        {
            Assert.Throws<FormatException>(() => Load(bytes[..length]));
        }

        Assert.StartsWith("TrailingData.", Assert.Throws<FormatException>(() => Load([.. bytes, 0])).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("UnknownField", "\"notes\":[]", "\"notes\":[],\"rows\":[]")]
    [InlineData("MissingField", "\"notes\":[],", "")]
    [InlineData("InvalidValue", "\"id\":\"study\"", "\"id\":\"\"")]
    [InlineData("MissingField", "\"library\":\"0.25.0\",", "")]
    [InlineData("MissingField", ",\"vectorBits\":256", "")]
    [InlineData("UnknownField", "\"vectorBits\":256", "\"vectorBits\":256,\"user\":\"me\"")]
    [InlineData("InvalidValue", "\"library\":\"0.25.0\"", "\"library\":\"\"")]
    [InlineData("InvalidValue", "\"runtime\":\".NET 11.0.1\"", "\"runtime\":\" \"")]
    [InlineData("InvalidValue", "\"operatingSystem\":\"Ubuntu 24.04.5 LTS\"", "\"operatingSystem\":\"\"")]
    [InlineData("InvalidValue", "\"architecture\":\"x64\"", "\"architecture\":64")]
    [InlineData("InvalidValue", "\"vectorBits\":256", "\"vectorBits\":-1")]
    [InlineData("InvalidValue", "\"vectorBits\":256", "\"vectorBits\":25.6")]
    [InlineData("InvalidValue", "\"rows\":9", "\"rows\":8")]
    [InlineData("InvalidValue", "\"rows\":9", "\"rows\":0")]
    [InlineData("InvalidValue", "rows-v1:883f", "rows-v2:883f")]
    [InlineData("InvalidValue", "rows-v1:883f", "rows-v1:883F")]
    [InlineData("InvalidValue", "rows-v1:883f", "rows-v1:883")]
    [InlineData("InvalidValue", "observed-cells-v1:a", "observed-cells-v1:g")]
    [InlineData("InvalidValue", ",\"observedCellFingerprint\":\"observed-cells-v1:a6988d2a0f8a0c15dba7e06fc35cc064841bf2444714779368ed55daa051df0b\"", "")]
    [InlineData("InvalidValue", "\"seed\":\"4101\"", "\"seed\":4101")]
    [InlineData("InvalidValue", "\"seed\":\"4101\"", "\"seed\":\"04101\"")]
    [InlineData("InvalidValue", "\"seed\":\"4101\"", "\"seed\":\"-1\"")]
    [InlineData("InvalidValue", "\"seed\":\"4101\"", "\"seed\":\"18446744073709551616\"")]
    [InlineData("InvalidValue", ",\"grid\":{\"groups\":[\"A\",\"B\",\"C\"],\"values\":[8,10,12],\"trialsPerCell\":10}", "")]
    [InlineData("InvalidValue", "[8,10,12]", "[8,10,10]")]
    [InlineData("InvalidValue", "\"trialsPerCell\":10", "\"trialsPerCell\":0")]
    [InlineData("UnknownType", "\"notes\":[]", "\"notes\":[{\"code\":\"other\",\"message\":\"m\"}]")]
    [InlineData("UnknownField", "\"notes\":[]", "\"notes\":[{\"code\":\"outsideObservedRange\",\"message\":\"m\",\"row\":1}]")]
    [InlineData("InvalidValue", "\"notes\":[]", "\"notes\":[{\"code\":\"missingCell\",\"message\":\"m\"}]")]
    [InlineData("InvalidValue", "\"notes\":[]", "\"notes\":[{\"code\":\"transformLearned\",\"message\":\"m\",\"column\":\"age\"}]")]
    [InlineData("InvalidValue", "\"notes\":[]", "\"notes\":[{\"code\":\"outsideObservedRange\",\"message\":\"m\",\"estimand\":\"B-A-at-12\"}]")]
    [InlineData("InvalidValue", "\"groups\":[\"A\",\"B\",\"C\"]", "\"groups\":[\"A\",\"B\",\"D\"]")]
    [InlineData("InvalidReference", "\"method\":\"wald\"", "\"method\":\"nuts\"")]
    [InlineData("InvalidValue", ",{\"method\":\"nuts\",\"status\":\"blocked\",\"reason\":\"StreamOverlap\",\"effects\":[],\"details\":[]}", "")]
    [InlineData("UnknownType", "\"status\":\"blocked\"", "\"status\":\"stopped\"")]
    [InlineData("InvalidValue", "\"status\":\"blocked\"", "\"status\":\"canceled\"")]
    [InlineData("InvalidValue", "\"status\":\"blocked\",\"reason\":\"StreamOverlap\"", "\"status\":\"succeeded\"")]
    [InlineData("InvalidValue", ",\"reason\":\"StreamOverlap\"", "")]
    [InlineData("InvalidValue", "\"effects\":[],\"details\":[]", "\"effects\":[],\"details\":[{\"name\":\"n\",\"value\":1}]")]
    [InlineData("InvalidValue", "\"status\":\"succeeded\"", "\"status\":\"failed\",\"reason\":\"r\"")]
    [InlineData("InvalidValue", "\"estimand\":\"B-A-at-12\"", "\"estimand\":\"other\"")]
    [InlineData("UnknownType", "\"kind\":\"maximumLikelihood\"", "\"kind\":\"median\"")]
    [InlineData("InvalidValue", "\"level\":0.95", "\"level\":95")]
    [InlineData("InvalidValue", "\"lower\":-0.452", "\"lower\":3")]
    [InlineData("InvalidValue", "\"upper\":2.93", "\"upper\":\"NaN\"")]
    [InlineData("InvalidValue", "\"value\":4", "\"value\":null")]
    [InlineData("RepeatedField", "{\"name\":\"iterations\",\"value\":4}", "{\"name\":\"n\",\"value\":4},{\"name\":\"n\",\"value\":5}")]
    public void ContentThatDoesNotFitTogetherIsRefused(string word, string old, string replacement)
    {
        ArgumentNullException.ThrowIfNull(old);
        Assert.Contains(old, s_versionOne, StringComparison.Ordinal);
        var start = s_versionOne.IndexOf(old, StringComparison.Ordinal);
        AssertInvalid(word, Build(string.Concat(s_versionOne.AsSpan(0, start), replacement, s_versionOne.AsSpan(start + old.Length))));
    }

    [Fact]
    public void ARecordNeedsAPlanThatCouldHaveRun()
    {
        AssertInvalid("InvalidValue", Build(s_versionOne, plan: File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "study.plan.v1.json"))));
        AssertInvalid("InvalidValue", Build(s_versionOne, plan: Encoding.UTF8.GetBytes(ChangePlan("\"units\": [", "  ],\n  \"sample\"", "\"units\": [\n"))));
        AssertInvalid("InvalidJson", Build(s_versionOne, plan: "{"u8.ToArray()));
        AssertInvalid("InvalidValue", Build(s_versionOne, trainingData: SavedTrainingData.None));

        // The builder itself gives a good file if nothing changes.
        Assert.Equal(Bytes(Example()), Build(s_versionOne));
    }

    [Fact]
    public void ANoteMustBeOneThatItsPlanAllows()
    {
        // This plan learns the center of the age and lets its estimand extrapolate.
        var record = s_examples["notes"]();
        using var text = new MemoryStream();
        record.Plan.Save(text);
        var content = Content(Bytes(record));
        const string learned = "\"code\":\"transformLearned\"", range = "\"code\":\"outsideObservedRange\"";
        Assert.Equal(2, Load(Build(content, text.ToArray())).Notes.Count);
        foreach (var changed in new[]
        {
            content.Replace("\"column\":\"age\"", "\"column\":\"group\"", StringComparison.Ordinal),
            content.Replace(learned, range, StringComparison.Ordinal),
            content.Replace(range, learned, StringComparison.Ordinal),
            content.Replace("\"estimand\":\"B-A-at-12\"}", "\"estimand\":\"other\"}", StringComparison.Ordinal),
            content[..content.IndexOf("\"notes\":[", StringComparison.Ordinal)] + "\"notes\":[]," + content[content.IndexOf("\"outcomes\"", StringComparison.Ordinal)..],
        })
        {
            Assert.NotEqual(content, changed);
            AssertInvalid("InvalidValue", Build(changed, text.ToArray()));
        }
    }

    [Fact]
    public void APopulationNoteNeedsPermissionToExtrapolate()
    {
        var target = PopulationTarget.Create("rate", "Census", "visit", PopulationPrediction.ProbabilityPerTrial,
            new PopulationCell(At(14, "A"), 1));
        var plan = Plan().WithPopulation(target.AllowExtrapolation());
        var bytes = Bytes(Finish(plan.Bind(Data(Original), OriginalRequest)));
        var loaded = Load(bytes);
        var note = Assert.Single(loaded.Notes);
        Assert.Equal((RunIssueCode.OutsideObservedRange, "rate", "age", false), (note.Code, note.EstimandId, note.Column, note.IsBlocking));
        Assert.Equal(bytes, Bytes(loaded));

        AssertInvalid("InvalidValue", Build(Content(bytes), PlanText(Plan().WithPopulation(target))));
    }

    [Fact]
    public void SavingStopsBeforeEveryNoteRepeatsALongPopulationName()
    {
        var id = new string('x', 32_768);
        var cells = Enumerable.Repeat(new PopulationCell(At(14, "A"), 1), 256).ToArray();
        var target = PopulationTarget.Create(id, "Census", "visit", PopulationPrediction.ProbabilityPerTrial, cells);
        var plan = Plan().WithPopulation(target.AllowExtrapolation());
        var record = Finish(plan.Bind(Data(Original), OriginalRequest));
        Assert.Equal(cells.Length, record.Notes.Count);

        // The plan fits. The IDs alone would take 8 MiB if the writer waited for the complete manifest.
        var limits = new SavedFileLimits { MaxManifestBytes = 128 * 1024 };
        plan.Save(Stream.Null, limits);
        using var stream = new MemoryStream();
        var allocated = AllocationCounter.Allocated(() => Assert.Throws<NotSupportedException>(() => record.Save(stream, limits)));
        Assert.InRange(allocated, 0, id.Length * cells.Length);
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void AGridNeedsNumbersThatItsColumnCanHoldAndTellApart()
    {
        AssertInvalid("InvalidValue", Build(Grid("[8,10,12.5]"), Typed("int32")));
        AssertInvalid("InvalidValue", Build(Grid("[8,10,9223372036854775808]"), Typed("int64")));
        AssertInvalid("InvalidValue", Build(Grid("[8,10,10.0000001]"), Typed("float32")));
        Assert.Equal(12.1, Load(Build(Grid("[8,10,12.1]"), Typed("float32"))).Request.ExpectedGrid!.Values[2]);
        Assert.Equal(12, Load(Build(s_versionOne, Typed("int32"))).Request.ExpectedGrid!.Values[2]);

        static string Grid(string values) => s_versionOne.Replace("[8,10,12]", values, StringComparison.Ordinal);
        static byte[] Typed(string type) => Encoding.UTF8.GetBytes(
            ChangePlan("\"kind\": \"continuous\",", "\"center\"", $"\"kind\": \"continuous\", \"type\": \"{type}\","));
    }

    [Fact]
    public void AGridMustIncludeEveryGroupThatAnEstimandNeeds()
    {
        // Six rows can fill two groups at three ages. The B - A comparison needs both A and B.
        var content = s_versionOne.Replace("\"rows\":9", "\"rows\":6", StringComparison.Ordinal);
        Assert.Equal(6, Load(Grid("[\"A\",\"B\"]")).RowCount);
        AssertInvalid("InvalidValue", Grid("[\"A\",\"C\"]"));
        AssertInvalid("InvalidValue", Grid("[\"B\",\"C\"]"));

        byte[] Grid(string groups) => Build(content.Replace("[\"A\",\"B\",\"C\"]", groups, StringComparison.Ordinal));
    }

    [Fact]
    public void AGridNeedsATrialCountThatItsColumnCanHold()
    {
        Check("uint8", 255, 256);
        Check("na_uint8", 254, 255); // The largest value stands for a missing count.
        Check("float16", 2048, 2049); // Half rounds 2049 to 2048.
        Check("float32", 16_777_216, 16_777_217);

        static void Check(string type, int valid, int invalid)
        {
            var plan = Encoding.UTF8.GetBytes(ChangePlan("\"name\": \"trials\",", "}", $"\"name\": \"trials\", \"type\": \"{type}\""));
            Assert.Equal(valid, Load(Build(Grid(valid), plan)).Request.ExpectedGrid!.TrialsPerCell);
            AssertInvalid("InvalidValue", Build(Grid(invalid), plan));
        }

        static string Grid(int trials) => s_versionOne.Replace("\"trialsPerCell\":10",
            FormattableString.Invariant($"\"trialsPerCell\":{trials}"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheLengthOfThePlanIsCheckedBeforeItIsCopied()
    {
        // The parser would refuse these bytes too, so the memory shows which check came first.
        var file = Build(s_versionOne, plan: new byte[40_000_000]);
        using var stream = new MemoryStream(file);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.StartsWith("LimitExceeded.", Assert.Throws<FormatException>(() => RunRecord.Load(stream)).Message, StringComparison.Ordinal);

        // The reader needs one copy of the file.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 60_000_000);
    }

    [Fact]
    public void AReasonInAFileFromAnotherProgramHasNoControlCharacters()
    {
        var file = Build(s_versionOne.Replace("\"reason\":\"StreamOverlap\"", "\"reason\":\"a\\n\\u001b[31mb\"", StringComparison.Ordinal));
        Assert.Equal("a\\u000A\\u001B[31mb", Load(file).Outcomes[1].Reason);
    }

    [Fact]
    public void ASmallFileWithManyCellsGivesAShortListOfIssues()
    {
        // A plan with more levels gives more cells still, because the cells are the product of the groups and the numbers.
        var file = Build(s_versionOne.Replace("\"rows\":9", "\"rows\":120000", StringComparison.Ordinal)
            .Replace("[8,10,12]", $"[{string.Join(',', Enumerable.Range(0, 40_000))}]", StringComparison.Ordinal));
        Assert.InRange(file.Length, 0, 300_000);
        var record = Load(file);
        Assert.InRange(record.Plan.Check(Data(Original), record.Request).Issues.Count, 1, 10_000);
    }

    [Fact]
    public void AMessageDoesNotQuoteTheFile()
    {
        foreach (var (old, replacement) in new[]
        {
            ("\"estimand\":\"B-A-at-12\"", "\"estimand\":\"SECRET\""), ("\"method\":\"wald\"", "\"method\":\"SECRET\""),
            ("[\"A\",\"B\",\"C\"]", "[\"A\",\"B\",\"SECRET\"]"), ("\"status\":\"blocked\"", "\"status\":\"SECRET\""), ("\"seed\":\"4101\"", "\"seed\":\"SECRET\""),
            ("rows-v1:883f", "SECRET"), ("[\"A\",\"B\",\"C\"]", "[\"SECRET\",\"SECRET\"]"),
            ("{\"name\":\"iterations\",\"value\":4}", "{\"name\":\"SECRET\",\"value\":[]}"),
        })
        {
            var file = Build(s_versionOne.Replace(old, replacement, StringComparison.Ordinal));
            Assert.DoesNotContain("SECRET", Assert.Throws<FormatException>(() => Load(file)).ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LimitsApplyToBothDirections()
    {
        var record = Example();
        var bytes = Bytes(record);
        Check(new SavedFileLimits { MaxFileBytes = bytes.Length }, new SavedFileLimits { MaxFileBytes = bytes.Length - 1 });
        Check(new SavedFileLimits { MaxColumns = 6 }, new SavedFileLimits { MaxColumns = 5 });
        Check(new SavedFileLimits { MaxArrays = 3 }, new SavedFileLimits { MaxArrays = 2 });

        void Check(SavedFileLimits enough, SavedFileLimits tooLow)
        {
            Assert.Equal(bytes, Bytes(Load(bytes, enough), enough));
            Assert.StartsWith("LimitExceeded.", Assert.Throws<FormatException>(() => Load(bytes, tooLow)).Message, StringComparison.Ordinal);
            using var stream = new MemoryStream();
            Assert.Throws<NotSupportedException>(() => record.Save(stream, tooLow));
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void AStreamIsNeeded()
    {
        Assert.Throws<ArgumentNullException>("source", () => RunRecord.Load(null!));
        Assert.Throws<ArgumentNullException>("destination", () => Example().Save(null!));
    }

    /// <summary>A new name for one of these choices would change the files, so this list must never change.</summary>
    [Fact]
    public void EachChoiceHasItsWord()
    {
        Assert.Equal(["notAttempted", "succeeded", "failed", "blocked", "canceled"], Words<MethodStatus>());
        Assert.Equal(["maximumLikelihood", "posteriorMean"], Words<EstimateKind>());
        Assert.Equal(["unsuccessful", "partial", "succeeded"], Words<RunStatus>());
        Assert.Equal(["planned", "exploratory"], Words<AnalysisKind>());
        Assert.Equal(["plannedAmendment", "exploratoryAnalysis"], Words<PlanChangeKind>());
        Assert.Equal(["probabilityPerTrial", "expectedSuccesses"], Words<PopulationPrediction>());
        Assert.Equal(["fitted", "newGroup", "averageOverGroups"], Words<PopulationGroup>());
        Assert.Equal(
        [
            "planIncomplete", "expectedGridRequired", "expectedGridUnused", "columnUnavailable", "unitMismatch", "missingValue", "duplicateRowKey",
            "invalidValue", "unexpectedLevel", "missingCell", "duplicateCell", "unexpectedCell", "trialCountMismatch", "designUnavailable",
            "transformLearned", "requiredGroupMissing", "estimandUnsupported", "outsideObservedRange", "planChangeUnexplained", "planUnchanged",
            "planChanged", "sameStudy", "suspectedReuse", "reuseNotChecked", "streamOverlap",
            "replayPlanChanged", "replayStudyChanged", "replayRowsChanged", "streamIdentityUnknown",
            "notAReplication", "estimateUnavailable", "estimateNotComparable", "drawsUnavailable",
            "reanalysisStudyChanged", "reanalysisRowsChanged", "reanalysisUnchanged",
        ], Words<RunIssueCode>());
        Assert.Equal(
        [
            "none", "bayesianFit", "bayesianUpdate", "bayesianMove", "bayesianPrior", "bayesianPredict", "bayesianResample", "bayesianUpdatePredict",
            "bayesianNewGroup", "bayesianNewGroupObservation", "bayesianGaussianProcess", "learningSplit", "learningBoostingRows",
            "learningBoostingColumns", "learningShapPermutation", "learningCandidate", "learningOutcomePermutation", "learningClusterStart",
            "numericsBootstrap", "numericsPermutation", "numericsMultinomial", "numericsForecast", "numericsStudySimulation",
            "numericsItemResponses", "regressionBlockBootstrap", "regressionParametricBootstrap", "regressionMixedBootstrap", "regressionPairsBootstrap",
            "regressionPermutation",
        ], Words<RandomStreamOperation>());

        static IEnumerable<string> Words<T>() where T : struct, Enum => Enum.GetValues<T>().Select(SavedWord.Of);
    }

    // The system in every record here, so that the bytes of a file do not depend on the computer that runs the tests.
    private static readonly RunEnvironment s_environment = new("0.25.0", ".NET 11.0.1", "Ubuntu 24.04.5 LTS", "x64", 256);

    private static RunRecord Finish(BoundAnalysis bound, params MethodOutcome[] outcomes) => RunRecordTests.Finish(bound, s_environment, outcomes);

    private static RunRecord Example()
    {
        var bound = Bind(Original);
        return Finish(bound, MethodOutcome.Succeeded(bound, Wald, [WaldEffect()], MethodValues.Empty.With("iterations", 4)),
            MethodOutcome.Blocked(bound, Nuts, "StreamOverlap"));
    }

    private static Cell[] CopyCells => [.. Original.Reverse().Select((cell, row) => cell with { Id = $"x{row}" })];

    private static RunRecord Copy()
    {
        var bound = Plan().Bind(Data(CopyCells), ReplicateTests.Replicate(ReplicateTests.OriginalRun(), 4101, [8, 10, 12], 10));
        return Finish(bound, MethodOutcome.Canceled(bound, Wald), MethodOutcome.Blocked(bound, Nuts, "StreamOverlap"));
    }

    private static RunRecord Changed()
    {
        var bound = ReplicateTests.ChangedPlan().Bind(Data(Replication), ReplicateTests.Replicate(ReplicateTests.OriginalRun(), 9203)
            .WithPlanChange(PlanChangeKind.PlannedAmendment, "A wider prior"));
        return Finish(bound, MethodOutcome.Canceled(bound, Wald));
    }

    private static RunRecord Again()
    {
        var bound = ReplicateTests.ChangedPlan().Bind(Data(Original), RunRequest.Reanalyze(Example(), 4102, AnalysisKind.Exploratory, "The sampler did not run")
            .WithExpectedGrid(OriginalRequest.ExpectedGrid!));
        return Finish(bound, MethodOutcome.Canceled(bound, Wald), MethodOutcome.Failed(bound, Nuts, "No start had a finite density."));
    }

    // The run in the middle leaves out the age, and the last one uses it again.
    private static RunRecord Chain()
    {
        var middle = Finish(ReanalysisTests.GroupsOnly().Bind(Data(Original), RunRequest.Reanalyze(Example(), 1, AnalysisKind.Exploratory, "Groups")));
        return Finish(Plan().Bind(Data(Original), RunRequest.Reanalyze(middle, 4103, AnalysisKind.Planned, "The slopes matter")
            .WithExpectedGrid(OriginalRequest.ExpectedGrid!)));
    }

    private static byte[] BuildAgain(string content, byte[]? earlierPlan = null) => BuildChanged(content, earlierPlan);

    private static byte[] BuildChanged(string content, byte[]? earlierPlan = null) =>
        Build(content, PlanText(ReplicateTests.ChangedPlan()), earlierPlan: earlierPlan ?? PlanText(Plan()));

    internal static byte[] PlanText(AnalysisPlan plan)
    {
        using var text = new MemoryStream();
        plan.Save(text);
        return text.ToArray();
    }

    internal static byte[] Build(string content, byte[]? plan = null, SavedTrainingData trainingData = SavedTrainingData.Derived, byte[]? earlierPlan = null,
        byte[]? olderPlan = null)
    {
        plan ??= PlanText(Plan());
        List<SavedArray> plans = [SavedArray.Create<byte>("plan", plan, plan.Length)];
        if (earlierPlan is not null)
        {
            plans.Add(SavedArray.Create<byte>("earlierPlan", earlierPlan, earlierPlan.Length));
        }

        if (olderPlan is not null)
        {
            plans.Add(SavedArray.Create<byte>("olderPlan1", olderPlan, olderPlan.Length));
        }

        using var stream = new MemoryStream();
        SavedFile.Write(stream, Format(), trainingData, writer => writer.WriteRawValue(content), plans, SavedFileLimits.Default);
        return stream.ToArray();
    }

    // Replaces the text of the plan from one place up to another.
    private static string ChangePlan(string start, string end, string replacement)
    {
        using var stream = new MemoryStream();
        Plan().Save(stream);
        var text = Encoding.UTF8.GetString(stream.ToArray());
        var from = text.IndexOf(start, StringComparison.Ordinal);
        return text[..from] + replacement + text[text.IndexOf(end, from, StringComparison.Ordinal)..];
    }

    // One version more than the library reads, so that a test can write a file of a later one.
    private static SavedFormat Format() => new("axiotypic.run-record", 3, SavedElementType.UInt8);

    private static SavedFile Open(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return SavedFile.Read(stream, Format(), SavedFileLimits.Default);
    }

    internal static string Content(byte[] bytes) => Open(bytes).Content.Value.GetRawText();

    private static void AssertInvalid(string word, byte[] bytes) =>
        Assert.StartsWith(word + ".", Assert.Throws<FormatException>(() => Load(bytes)).Message, StringComparison.Ordinal);

    internal static byte[] Bytes(RunRecord record, SavedFileLimits? limits = null)
    {
        using var stream = new MemoryStream();
        record.Save(stream, limits);
        return stream.ToArray();
    }

    internal static RunRecord Load(byte[] bytes, SavedFileLimits? limits = null)
    {
        using var stream = new MemoryStream(bytes);
        return RunRecord.Load(stream, limits);
    }
}
