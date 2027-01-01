// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The use of an analysis plan from F#, and the F# half of a check that a plan saved in one language binds in the same way
/// in the other. PlanExchangeTests.cs in the C# test project is the other half.
module Axiotypic.Statistics.Modeling.FSharp.Tests.AnalysisPlanTests

open System
open System.IO
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.DataFrames
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Numerics.Serialization
open Xunit

[<Literal>]
let private FolderVariable = "AXIOTYPIC_PLAN_EXCHANGE"

/// The plan in docs/statistical-replication.md.
let private createPlan () =
    let age = Formula.Continuous<float>("age", Center.At 10.0)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let at12 = Profile.Empty.With("age", 12.0)

    AnalysisPlan
        .Create("task-success-v1", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
        .WithEstimand(Estimand.LogOddsRatio("B-A-at-12", at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(
            MethodSpec
                .Create("wald", "wald-logit", 1, "B-A-at-12")
                .WithSettings(MethodValues.Empty.With("level", 0.95).With("maxIterations", 50).With("tolerance", 1e-9))
        )
        .WithMethod(
            MethodSpec
                .Create("nuts", "nuts-logit", 1, "B-A-at-12")
                .WithSettings(
                    MethodValues.Empty
                        .With("chains", 4)
                        .With("warmup", 1000)
                        .With("draws", 2000)
                        .With("level", 0.95)
                        .With("priorMean", 0)
                        .With("priorStandardDeviation", 1)
                )
                .WithStreams(RandomStreamOperation.BayesianFit, 4)
        )

let private frame prefix (groups: string) ages (successes: int array) trials =
    let frame = DataFrame()
    let rows =
        [|
            for group in groups do
                for age in ages -> string group, age
        |]
    frame.Add(Series.Create(Array.init rows.Length (fun row -> $"{prefix}{row + 1}"), name = "cell"))
    frame.Add(Series.Create(Array.map snd rows, name = "age"))
    frame.Add(Series.Create(Array.map fst rows, name = "group"))
    frame.Add(Series.Create(successes, name = "successes"))
    frame.Add(Series.Create(Array.create rows.Length trials, name = "trials"))
    frame

let private request seed ages trials =
    RunRequest.Original(seed).WithExpectedGrid(BinomialGrid.Create([| "A"; "B"; "C" |], ages, trials))

let private studies () =
    let create name prefix groups ages successes trials seed =
        StudyData.FromFrame(name, "v1", frame prefix groups ages successes trials).WithUnit("age", "year"),
        request seed ages trials

    [
        create "original" "o" "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10 4101UL
        create "replication" "r" "CBA" [| 10.0; 12.0; 14.0 |] [| 9; 13; 16; 11; 14; 17; 6; 9; 12 |] 20 9203UL
    ]

/// The design and then the weights of the estimand, for each study. The C# half writes the same bytes.
let private bits (plan: AnalysisPlan) =
    [|
        for data, request in studies () do
            let bound = plan.Bind(data, request)
            let design = bound.Specification.Design

            for row in 0 .. design.RowCount - 1 do
                for value in design.RowSpan(row).ToArray() do
                    yield! BitConverter.GetBytes value

            for value in bound.Resolve("B-A-at-12").Contrast.RowSpan(0).ToArray() do
                yield! BitConverter.GetBytes value
    |]

let private save (plan: AnalysisPlan) =
    use stream = new MemoryStream()
    plan.Save stream
    stream.ToArray()

[<Fact>]
let ``A plan written in FSharp has the documented text`` () =
    let expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "study.plan.json"))
    Assert.Equal(expected.ReplaceLineEndings "\n", Text.Encoding.UTF8.GetString(save (createPlan ())))

/// The example in docs/saved-files.md.
let private loadPlan (file: Stream) =
    let info = SavedFileInfo.Read file
    file.Position <- 0L // Go back to the start, because Read has moved past the manifest.

    match info.Format with
    | "axiotypic.analysis-plan" -> AnalysisPlan.Load file
    | "axiotypic.run-record" -> (RunRecord.Load file).Plan
    | _ -> raise (NotSupportedException "The file holds neither a plan nor a run record.")

[<Theory>]
[<InlineData "study.plan.json">]
[<InlineData "original.v1.run">]
let ``A program can choose the loader`` (name: string) =
    use file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, name))
    Assert.Equal("task-success-v1", (loadPlan file).Id)

    use schema = new MemoryStream()
    DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 1.0; 2.0 |]).Build().Schema.Save schema
    schema.Position <- 0L
    Assert.Throws<NotSupportedException>(fun () -> loadPlan schema |> ignore) |> ignore

[<Fact>]
let ``Issues can be matched by code`` () =
    let data, request = List.head (studies ())
    let changed = StudyData.FromFrame("original", "v2", frame "o" "ABC" [| 8.0; 10.0 |] [| 2; 3; 3; 5; 4; 6 |] 10)
    let check = createPlan().Check(changed.WithUnit("age", "year"), request)
    Assert.False check.IsValid
    Assert.Contains("cannot be bound", string check)

    let missing =
        [
            for issue in check.Issues do
                match issue.Code with
                | RunIssueCode.MissingCell -> issue.Message
                | code -> failwith $"unexpected {code}"
        ]

    Assert.Equal<string list>(
        [
            "No row has 'group' = 'A' and 'age' = 12."
            "No row has 'group' = 'B' and 'age' = 12."
            "No row has 'group' = 'C' and 'age' = 12."
        ],
        missing
    )

    Assert.Empty(createPlan().Check(data, request).Issues)

[<Fact>]
let ``An optional property has no value until the plan sets it`` () =
    let age = Formula.Continuous<float>("age", Center.At 10.0)
    let plan = AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(Formula.Intercept + age))
    Assert.True((Option.ofObj plan.Sample).IsNone)
    let found, value = Profile.Empty.With("age", 12.0).TryGetValue<float> "age"
    Assert.True found
    Assert.Equal(12.0, value)

[<Fact>]
let ``A fixed center gives an estimand the same prior in each study`` () =
    for data, request in studies () do
        let effect = createPlan().Bind(data, request).Resolve "B-A-at-12"
        Assert.Equal(5.0, effect.UnitPriorVariance)

/// The record that the C# half also makes: rounded estimates for the first study, and a method that failed.
let private createRecord (plan: AnalysisPlan) =
    let data, request = List.head (studies ())
    let bound = plan.Bind(data, request)
    let run = bound.StartRun()
    let details = MethodValues.Empty.With("standardError", 0.863)

    let effect = ReportedEffect.Create("B-A-at-12", EstimateKind.MaximumLikelihood, 1.239, 0.95, -0.452, 2.930, details)

    run.Record(MethodOutcome.Succeeded(bound, "wald", [| effect |]))
    run.Record(MethodOutcome.Failed(bound, "nuts", "No start had a finite density."))
    run.Finish()

/// The second study as a replication of the first, with a seed. The C# half does the same.
let private replicate (original: RunRecord) seed =
    let data, request = List.last (studies ())

    let request =
        RunRequest
            .Replicate(original, seed, "Other schools and other pupils")
            .WithExpectedGrid(nonNull request.ExpectedGrid)

    original.Plan.Bind(data, request)

/// The same seed as the first study, so the second method must not run.
let private createReplication original =
    let bound = replicate original 4101UL
    let run = bound.StartRun()
    run.Record(MethodOutcome.Blocked(bound, "nuts", "StreamOverlap"))
    run.Finish()

/// The sampler failed for the first record, so this analysis has another prior. The C# half makes the same choices.
let private reanalyze (original: RunRecord) =
    let data, _ = List.head (studies ())
    let age = Formula.Continuous<float>("age", Center.At 10.0)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])

    let plan =
        AnalysisPlan
            .Create("task-success-v2", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
            .WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete "cell")
            .WithEstimand(original.Plan.Estimands[0])
            .WithMethod(
                MethodSpec
                    .Create("nuts", "nuts-logit", 1, "B-A-at-12")
                    .WithSettings(MethodValues.Empty.With("priorStandardDeviation", 2))
                    .WithStreams(RandomStreamOperation.BayesianFit, 4)
                    .WithCode(MethodCode.Create("https://example.org/analysis", "4f2a", "Fit.run"))
            )

    let request = RunRequest.Reanalyze(original, 4102UL, AnalysisKind.Exploratory, "A wider prior")
    let bound = plan.Bind(data, request)
    let run = bound.StartRun()
    run.Record(MethodOutcome.Failed(bound, "nuts", "No start had a finite density."))
    run.Finish()

[<Fact>]
let ``Another analysis of a study names the earlier record and says why`` () =
    let original = createRecord (createPlan ())

    match Option.ofObj (reanalyze original).Request.Reanalyzed with
    | None -> failwith "no earlier run"
    | Some earlier ->
        Assert.Equal(original.ComputeFingerprint(), earlier.RunFingerprint)
        Assert.Equal((AnalysisKind.Exploratory, "A wider prior"), (earlier.Kind, earlier.Reason))

    // A copy of the study with another name is not the same study.
    let data =
        StudyData.FromFrame("copy", "v1", frame "o" "ABC" [| 8.0; 10.0; 12.0 |] [| 2; 3; 4; 3; 5; 7; 4; 6; 8 |] 10)
    let request = RunRequest.Reanalyze(original, 4102UL, AnalysisKind.Planned, "Another seed")
    let grid = nonNull original.Request.ExpectedGrid

    let issue = Assert.Single(createPlan().Check(data.WithUnit("age", "year"), request.WithExpectedGrid grid).Issues)

    Assert.Equal((RunIssueCode.ReanalysisStudyChanged, true), (issue.Code, issue.IsBlocking))

/// The sampler failed in both attempts, so only the first one has an estimate. The C# half checks the same facts.
let private checkHistory (original: RunRecord) (again: RunRecord) =
    let history = StudyHistory.Create(again, original)
    Assert.Equal(original.ComputeFingerprint(), history.Primary.RunFingerprint)
    let estimates = history.Compare("B-A-at-12").Estimates

    let codes =
        [
            for item in estimates ->
                item.Attempt.Number, string item.MethodId, item.Issue |> Option.ofObj |> Option.map _.Code
        ]

    let failed = Some RunIssueCode.EstimateUnavailable
    Assert.Equal<(int * string * RunIssueCode option) list>(
        [ 1, "wald", None; 1, "nuts", failed; 2, "nuts", failed ],
        codes
    )
    Assert.Equal<float list>(
        [ 1.239 ],
        [ for effect in estimates |> Seq.choose (_.Effect >> Option.ofObj) -> effect.Estimate ]
    )

[<Fact>]
let ``A history has every attempt at a study and refuses a missing one`` () =
    let original = createRecord (createPlan ())
    let again = reanalyze original
    checkHistory original again
    let error = Assert.Throws<ArgumentException>(fun () -> StudyHistory.Create again |> ignore)
    Assert.Contains("no record here is that run", error.Message)

[<Fact>]
let ``A replay compares its numbers with those of the record`` () =
    let original = createRecord (createPlan ())
    let data, _ = List.head (studies ())
    Assert.Contains("No start had a finite density.", string original)
    let bound = original.Plan.Bind(data, RunRequest.Replay original)
    let run = bound.StartRun()

    let effect = ReportedEffect.Create("B-A-at-12", EstimateKind.MaximumLikelihood, 1.239, 0.95, -0.452, 2.930)

    run.Record(MethodOutcome.Succeeded(bound, "wald", [| effect |]))
    let replay = run.Finish()

    for comparison in [ ReplayComparison.Compare(original, replay); ReplayComparison.Compare(original, replay, 1e-9) ] do
        Assert.Contains("Replay: Inconclusive.", string comparison)
        Assert.Equal<ReplayResult list>(
            [ ReplayResult.Match; ReplayResult.Inconclusive ],
            [ for m in comparison.Methods -> m.Result ]
        )

let private saveRecord (record: RunRecord) =
    use stream = new MemoryStream()
    record.Save stream
    stream.ToArray()

[<Fact>]
let ``A record gives an estimate only for a method that succeeded`` () =
    let record = createRecord (createPlan ())
    Assert.Equal(RunStatus.Partial, record.Status)
    Assert.Same(RunEnvironment.Current, record.Environment)

    let estimates =
        [
            for outcome in record.Outcomes do
                match outcome.Status with
                | MethodStatus.Succeeded ->
                    outcome.MethodId, Some(record.Effect(outcome.MethodId, "B-A-at-12").Estimate)
                | _ -> outcome.MethodId, None
        ]

    Assert.Equal<(string * float option) list>([ "wald", Some 1.239; "nuts", None ], estimates)
    Assert.Equal(Some "No start had a finite density.", Option.ofObj record.Outcomes[1].Reason)
    Assert.True((Option.ofObj record.Outcomes[0].Streams).IsNone)

[<Fact>]
let ``A replication with the seed of the first study blocks only the random method`` () =
    let original = createRecord (createPlan ())
    Assert.Empty((replicate original 9203UL).Notes)
    let bound = replicate original 4101UL
    let note = Assert.Single bound.Notes
    Assert.Equal((RunIssueCode.StreamOverlap, IssueScope.Method), (note.Code, note.Scope))
    Assert.Equal(Some "nuts", Option.ofObj note.MethodId)
    Assert.True(bound.IsBlocked "nuts")
    Assert.False(bound.IsBlocked "wald")

[<Fact>]
let ``A method with unknown streams is blocked in a replication`` () =
    let sampler = MethodSpec.Create("stan", "stan-logit", 1, "B-A-at-12").WithUnknownStreams()
    Assert.True sampler.IsRandomized
    Assert.True((Option.ofObj (sampler.FindStreams 9203UL)).IsNone)

    let plan = createPlan().WithMethod sampler
    let data, request = List.head (studies ())
    let bound = plan.Bind(data, request)
    let run = bound.StartRun()
    run.Record(MethodOutcome.Failed(bound, "stan", "No chain finished."))
    let bound = replicate (run.Finish()) 9203UL

    Assert.Equal<(RunIssueCode * string option) list>(
        [ RunIssueCode.StreamIdentityUnknown, Some "nuts"; RunIssueCode.StreamIdentityUnknown, Some "stan" ],
        [ for note in bound.Notes -> note.Code, Option.ofObj note.MethodId ]
    )

    Assert.False(bound.IsBlocked "wald")

[<Fact>]
let ``A copy with new keys in reverse order is suspected`` () =
    let original = createRecord (createPlan ())
    let _, request = List.head (studies ())
    // The rows of the first study from last to first, with the keys x1 to x9.
    let copy = frame "x" "CBA" [| 12.0; 10.0; 8.0 |] [| 8; 6; 4; 7; 5; 3; 4; 3; 2 |] 10
    let data = StudyData.FromFrame("copy", "v1", copy).WithUnit("age", "year")

    let request =
        RunRequest
            .Replicate(original, 9203UL, "Other schools and other pupils")
            .WithExpectedGrid(nonNull request.ExpectedGrid)

    let issue = Assert.Single(original.Plan.Check(data, request).Issues)
    Assert.Equal((RunIssueCode.SuspectedReuse, IssueScope.Comparison), (issue.Code, issue.Scope))
    Assert.True issue.IsBlocking

    // The issue is about the comparison, so each method can still run.
    let bound = original.Plan.Bind(data, request)
    Assert.False(bound.IsBlocked "wald" || bound.IsBlocked "nuts")

[<Fact>]
let ``A replication with a changed plan says what changed and why`` () =
    let original = createRecord (createPlan ())
    let plan = createPlan().WithMethod(MethodSpec.Create("score", "score-logit", 1, "B-A-at-12"))
    let data, request = List.last (studies ())

    let request =
        RunRequest
            .Replicate(original, 9203UL, "Other schools and other pupils")
            .WithExpectedGrid(nonNull request.ExpectedGrid)

    Assert.False(plan.Check(data, request).IsValid)

    let bound = plan.Bind(data, request.WithPlanChange(PlanChangeKind.PlannedAmendment, "One more method"))

    let note = Assert.Single bound.Notes
    Assert.Equal((RunIssueCode.PlanChanged, IssueScope.Comparison), (note.Code, note.Scope))

    match Option.ofObj bound.Request.Parent with
    | None -> failwith "no earlier run"
    | Some parent ->
        let difference = Assert.Single(PlanDifference.Find(parent.Plan, plan))
        Assert.Equal((PlanPart.Method, Some "score"), (difference.Part, Option.ofObj difference.Name))
        Assert.True((Option.ofObj difference.Earlier).IsNone)

/// What the authors say about both studies. The C# half makes the same choices.
let private createReport (record: RunRecord) =
    let disclosure =
        Disclosure
            .Create(AnalysisKind.Planned, "https://example.org/analysis, commit 4f2a", "Ask the data committee.")
            .WithRemark("The counts are made up.")
            .WithSignificantDigits(2)
            .ReleaseDetails("wald", "standardError")

    match Option.ofObj record.Request.Parent with
    | None -> PublicReport.Create(record, disclosure.ReleaseReason "nuts")
    | Some _ -> PublicReport.Create(record, disclosure)

/// The report about the second attempt. The C# half makes the same one.
let private createHistoryReport (original: RunRecord) (again: RunRecord) =
    let disclosure =
        Disclosure.Create(
            AnalysisKind.Exploratory,
            "https://example.org/analysis, commit 4f2a",
            "Ask the data committee."
        )

    let history = StudyHistory.Create(original, again)
    PublicReport.Create(history, 2, disclosure.ReleaseAttemptReason history.Attempts[1])

let private saveReport (report: PublicReport) =
    use stream = new MemoryStream()
    report.Save stream
    stream.ToArray()

[<Fact>]
let ``A public report has only what its authors release`` () =
    let record = createRecord (createPlan ())
    let report = createReport record
    let effect = Assert.Single report.Outcomes[0].Effects
    Assert.Equal((1.2, -0.45, 2.9, 0.95), (effect.Estimate, effect.Lower, effect.Upper, effect.Level))
    Assert.Equal((true, 0.86), effect.Details.TryGetNumber "standardError")
    Assert.Equal(Some "No start had a finite density.", Option.ofObj report.Outcomes[1].Reason)

    let withheld = [ for item in report.Withheld -> item.Part, Option.ofObj item.MethodId ]

    Assert.Equal<(WithheldPart * string option) list>(
        [
            WithheldPart.Rows, None
            WithheldPart.Fingerprints, None
            WithheldPart.Digits, None
            WithheldPart.ExpectedGrid, None
        ],
        withheld
    )

    let text = Text.Encoding.UTF8.GetString(saveReport report)
    Assert.DoesNotContain(record.RowFingerprint, text)
    Assert.DoesNotContain(record.RowFingerprint, string report)
    Assert.Contains("Ask the data committee.", string report)

    // The authors of this record did not say that the plan came first.
    let exploratory = Disclosure.Create(AnalysisKind.Exploratory, "commit 4f2a", "Nobody can get the rows.")
    Assert.Contains("The analysis is exploratory.", string (PublicReport.Create(record, exploratory)))

[<Fact>]
let ``A report of a later attempt lists every attempt`` () =
    let original = createRecord (createPlan ())
    let history = StudyHistory.Create(original, reanalyze original)
    let disclosure = Disclosure.Create(AnalysisKind.Exploratory, "commit 4f2a", "Nobody can get the rows.")
    let report = PublicReport.Create(history, 2, disclosure)

    let attempts =
        [
            for item in report.Attempts ->
                item.Number,
                item.Earlier |> Option.ofObj |> Option.map _.Number,
                Option.ofNullable item.Kind,
                Option.ofObj item.Reason
        ]

    Assert.Equal<(int * int option * AnalysisKind option * string option) list>(
        [ 1, None, None, None; 2, Some 1, Some AnalysisKind.Exploratory, None ],
        attempts
    )
    Assert.DoesNotContain("A wider prior", string report)
    let released = PublicReport.Create(history, 2, disclosure.ReleaseAttemptReason history.Attempts[1])
    Assert.Equal(Some "A wider prior", released.Attempt |> Option.ofObj |> Option.bind (_.Reason >> Option.ofObj))

    // Without the history, a reader could take the later analysis for the only one.
    Assert.Throws<ArgumentException>(fun () -> PublicReport.Create(history.Attempts[1].Record, disclosure) |> ignore)
    |> ignore

[<Fact>]
let ``A setting is found by its name and type`` () =
    let settings = createPlan().Methods[0].Settings

    match settings.TryGetNumber "maxIterations" with
    | true, limit -> Assert.Equal(50.0, limit)
    | _ -> failwith "no limit"

    Assert.False(fst (settings.TryGetText "maxIterations"))

let private inFolder test =
    match Option.ofObj (Environment.GetEnvironmentVariable FolderVariable) with
    | Some folder -> test folder true
    | None ->
        let folder = Directory.CreateTempSubdirectory "axiotypic-plan-"

        try
            test folder.FullName false
        finally
            folder.Delete true

let private saveAll folder =
    let plan = createPlan ()
    File.WriteAllBytes(Path.Combine(folder, "study.plan.json"), save plan)
    File.WriteAllBytes(Path.Combine(folder, "study.bits"), bits plan)
    File.WriteAllBytes(Path.Combine(folder, "original.run"), saveRecord (createRecord plan))
    File.WriteAllBytes(Path.Combine(folder, "replication.run"), saveRecord (createReplication (createRecord plan)))
    File.WriteAllBytes(Path.Combine(folder, "reanalysis.run"), saveRecord (reanalyze (createRecord plan)))
    File.WriteAllBytes(Path.Combine(folder, "original.report.json"), saveReport (createReport (createRecord plan)))

    File.WriteAllBytes(
        Path.Combine(folder, "replication.report.json"),
        saveReport (createReport (createReplication (createRecord plan)))
    )

    File.WriteAllBytes(
        Path.Combine(folder, "reanalysis.report.json"),
        saveReport (createHistoryReport (createRecord plan) (reanalyze (createRecord plan)))
    )

[<Fact>]
let Save () = inFolder (fun folder _ -> saveAll folder)

[<Fact>]
let Load () =
    inFolder (fun folder isShared ->
        if not isShared then saveAll folder
        let bytes = File.ReadAllBytes(Path.Combine(folder, "study.plan.json"))
        use stream = new MemoryStream(bytes)
        let plan = AnalysisPlan.Load stream
        // The same plan has the same bytes, whichever language wrote it.
        Assert.Equal<byte>(bytes, save plan)
        Assert.Equal<byte>(bytes, save (createPlan ()))
        Assert.Equal<byte>(File.ReadAllBytes(Path.Combine(folder, "study.bits")), bits plan)

        // The fingerprints in the record come from rows that each language made for itself.
        let bytes = File.ReadAllBytes(Path.Combine(folder, "original.run"))
        use stream = new MemoryStream(bytes)
        Assert.Equal<byte>(bytes, saveRecord (RunRecord.Load stream))
        Assert.Equal<byte>(bytes, saveRecord (createRecord plan))

        // The replication starts from the record in the file, which the other language can have made.
        use stream = new MemoryStream(bytes)
        let bytes = File.ReadAllBytes(Path.Combine(folder, "replication.run"))
        Assert.Equal<byte>(bytes, saveRecord (createReplication (RunRecord.Load stream)))

        // So does the other analysis of the first study. Its link names the bytes of the file.
        let first = File.ReadAllBytes(Path.Combine(folder, "original.run"))
        use stream = new MemoryStream(first)
        let bytes = File.ReadAllBytes(Path.Combine(folder, "reanalysis.run"))
        Assert.Equal<byte>(bytes, saveRecord (reanalyze (RunRecord.Load stream)))
        use stream = new MemoryStream(bytes)
        let earlier = nonNull (RunRecord.Load stream).Request.Reanalyzed
        use stream = new MemoryStream(first)
        use later = new MemoryStream(bytes)
        let original, again = RunRecord.Load stream, RunRecord.Load later
        checkHistory original again
        let report = File.ReadAllBytes(Path.Combine(folder, "reanalysis.report.json"))
        Assert.Equal<byte>(report, saveReport (createHistoryReport original again))
        use saved = new MemoryStream(report)
        let choices = (PublicReport.Load saved).Disclosure
        Assert.Equal<byte>(report, saveReport (PublicReport.Create(StudyHistory.Create(original, again), 2, choices)))
        let hash = Convert.ToHexStringLower(Security.Cryptography.SHA256.HashData first)
        Assert.Equal($"run-v1:{hash}", earlier.RunFingerprint)
        Assert.Equal((AnalysisKind.Exploratory, "A wider prior"), (earlier.Kind, earlier.Reason))

        // Each report says what this language says about the record, and can be made again from its own file.
        for name, earlier, reason, estimates in
            [
                "original", None, Some "No start had a finite density.", [ 1.2 ]
                "replication", Some "original", None, []
            ] do
            use stream = File.OpenRead(Path.Combine(folder, $"{name}.run"))
            let record = RunRecord.Load stream
            let bytes = File.ReadAllBytes(Path.Combine(folder, $"{name}.report.json"))
            Assert.Equal<byte>(bytes, saveReport (createReport record))
            use stream = new MemoryStream(bytes)
            let report = PublicReport.Load stream
            Assert.Equal<byte>(bytes, saveReport (PublicReport.Create(record, report.Disclosure)))
            Assert.Equal((name, "v1", 9, 4101UL), (report.StudyId, report.Revision, report.RowCount, report.Seed))
            Assert.Equal(AnalysisKind.Planned, report.Disclosure.Kind)
            Assert.Equal(earlier, Option.ofObj report.Parent |> Option.map _.StudyId)
            Assert.Equal(reason, Option.ofObj report.Outcomes[1].Reason)
            Assert.Equal<float list>(estimates, [ for effect in report.Outcomes[0].Effects -> effect.Estimate ]))

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("Axiotypic.Statistics.Modeling.Tests",
             "PlanExchangeTests",
             "Axiotypic.Statistics.Modeling.FSharp.Tests",
             "AnalysisPlanTests")>]
[<InlineData("Axiotypic.Statistics.Modeling.FSharp.Tests",
             "AnalysisPlanTests",
             "Axiotypic.Statistics.Modeling.Tests",
             "PlanExchangeTests")>]
let ``a plan saved in one language binds in a new process of the other`` writer writerClass reader readerClass =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-plan-"

        try
            do! ExchangeProcess.run writer (writerClass + ".Save") FolderVariable folder.FullName
            Assert.Equal(8, folder.GetFiles().Length)
            do! ExchangeProcess.run reader (readerClass + ".Load") FolderVariable folder.FullName
        finally
            folder.Delete true
    }
