// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# half of a check that one language can replicate a study of the other, also when something is wrong with it.
/// ReplicationExchangeTests.cs in the C# test project is the other half and describes the steps.
module Axiotypic.Statistics.Bayesian.FSharp.Tests.ReplicationExchangeTests

open System
open System.IO
open System.Threading
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.Statistics.Regression
open Xunit
open Axiotypic.Statistics.Bayesian.FSharp.Tests.PosteriorExchangeTests
open Axiotypic.Statistics.Bayesian.FSharp.Tests.ReplicationTests

let private effect = "B-A-at-12"
let private unverified = "three-streams"

/// One later study. ReplicationExchangeTests.cs has the same list, and says what each field holds.
type private Case =
    {
        Name: string
        Earlier: string
        Seed: uint64
        Cells: Cell array
        Block: RunIssueCode option
        WaldIssues: RunIssueCode list
        HasWaldChange: bool
        NutsIssues: RunIssueCode list
        HasNutsChange: bool
    }

// The first study in another order and with other keys, and then with one other count.
let private copied = observed false |> Array.rev |> Array.mapi (fun i cell -> { cell with Id = $"new{i}" })

let private recounted = Array.updateAt 0 { copied[0] with Successes = copied[0].Successes - 1 } copied

let private cases =
    let independent =
        {
            Name = "independent"
            Earlier = "original"
            Seed = 9203UL
            Cells = observed true
            Block = None
            WaldIssues = []
            HasWaldChange = true
            NutsIssues = []
            HasNutsChange = true
        }

    let blocked name code issues =
        { independent with
            Name = name
            Block = Some code
            NutsIssues = issues @ [ RunIssueCode.EstimateUnavailable; code ]
            HasNutsChange = false
        }

    [
        independent
        { blocked "reused-seed" RunIssueCode.StreamOverlap [] with Seed = 4101UL }

        // Two of the four chains have the random numbers of the first study.
        { blocked "shared-chains" RunIssueCode.StreamOverlap [ RunIssueCode.PlanChanged ] with
            Earlier = "two-chains"
            Seed = 4101UL
            WaldIssues = [ RunIssueCode.PlanChanged ]
        }
        { blocked "unknown-streams" RunIssueCode.StreamIdentityUnknown [] with Earlier = "unknown" }

        // The plan names three streams for four chains. They block no study, but nothing can verify them after the runs.
        { independent with
            Name = "unverified-streams"
            Earlier = unverified
            NutsIssues = [ RunIssueCode.StreamIdentityUnknown ]
            HasNutsChange = false
        }
        { independent with
            Name = "copy"
            Cells = copied
            WaldIssues = [ RunIssueCode.SuspectedReuse ]
            HasWaldChange = false
            NutsIssues = [ RunIssueCode.SuspectedReuse ]
            HasNutsChange = false
        }
        { independent with Name = "recounted"; Cells = recounted }

        // Without a grid there is no fingerprint of the cells, so nothing finds the copy. A note says so.
        { independent with
            Name = "unchecked-copy"
            Earlier = "no-grid"
            Cells = copied
            WaldIssues = [ RunIssueCode.ReuseNotChecked ]
            NutsIssues = [ RunIssueCode.ReuseNotChecked ]
        }

        // Both samplers ran, because the second analyst did not say that this study replicates another.
        { independent with
            Name = "unlinked"
            Seed = 4101UL
            WaldIssues = [ RunIssueCode.NotAReplication ]
            HasWaldChange = false
            NutsIssues = [ RunIssueCode.NotAReplication; RunIssueCode.StreamOverlap ]
            HasNutsChange = false
        }
    ]

/// The plan of the example with few draws, and limits that they pass.
let private planWith chains hasGrid (change: MethodSpec -> MethodSpec) =
    let age = Formula.Continuous<float>("age", Center.At 10.)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let at12 = Profile.Empty.With("age", 12.)
    let rows = SampleRule.RequireComplete "cell"
    let checks = SamplingCheckOptions(3., 0, 0., 1000, 1000)
    let recipe = NutsRecipe(Chains = chains, Warmup = 100, Draws = 60, Checks = checks)
    let nuts = BayesianLogit.Plan("nuts", CoefficientPrior.IndependentNormal(0., 1.), recipe, 0.95, effect)

    AnalysisPlan
        .Create("task-success", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
        .WithUnit("age", "year")
        .WithSample(if hasGrid then rows.RequireBinomialGrid("group", "age", "trials") else rows)
        .WithEstimand(Estimand.LogOddsRatio(effect, at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(WaldLogit.Plan("wald", CountFitOptions(MaxIterations = 50, Tolerance = 1e-9), 0.95, effect))
        .WithMethod(change nuts)

let private plan () = planWith 4 true id

let private grid (cells: Cell array) =
    let ages = cells |> Array.map _.Age |> Array.distinct |> Array.sort
    BinomialGrid.Create([| "A"; "B"; "C" |], ages, cells[0].Trials)

let private data name cells = StudyData.FromFrame(name, "v1", frame cells).WithUnit("age", "year")

let private save folder name (record: RunRecord) (draws: Posterior | null) =
    using (File.Create(Path.Combine(folder, name + ".run"))) record.Save

    match draws with
    | null -> ()
    | draws -> using (File.Create(Path.Combine(folder, name + ".posterior"))) draws.Save

let private loadRecord folder name = using (File.OpenRead(Path.Combine(folder, name + ".run"))) RunRecord.Load

let private loadDraws folder name =
    using (File.OpenRead(Path.Combine(folder, name + ".posterior"))) ParameterDraws.Load<Posterior>

let private estimands (draws: Posterior) = draws["estimands"].Draws()

let private fit (bound: BoundAnalysis) =
    let token = TestContext.Current.CancellationToken
    let run = bound.StartRun()
    run.Record(WaldLogit.Run(bound, "wald", token).Outcome)

    // A sampler that starts looks at this token first, and its outcome is then Canceled and not Blocked.
    let isBlocked = bound.IsBlocked "nuts"
    let sampled =
        BayesianLogit.Run(bound, "nuts", cancellationToken = (if isBlocked then CancellationToken true else token))
    run.Record sampled.Outcome
    Assert.Equal(isBlocked, isNull sampled.Sampling)
    run.Finish(), sampled.Posterior

/// Stands for another program that gets the same results. BayesianLogit does not run a plan with the wrong streams.
let private fitElsewhere (bound: BoundAnalysis) cells =
    let request = RunRequest.Original(bound.Request.Seed).WithExpectedGrid(grid cells)
    let record, draws = fit ((plan ()).Bind(data "study" cells, request))
    let run = bound.StartRun()

    for outcome in record.Outcomes do
        run.Record(MethodOutcome.Succeeded(bound, outcome.MethodId, Seq.toArray outcome.Effects, outcome.Details))

    run.Finish(), draws

let private saveOriginals folder =
    let bind (plan: AnalysisPlan) hasGrid =
        let cells = observed false
        let request = RunRequest.Original 4101UL
        plan.Bind(data "original" cells, (if hasGrid then request.WithExpectedGrid(grid cells) else request))

    using (File.Create(Path.Combine(folder, "study.plan.json"))) (plan ()).Save
    let record, draws = fit (bind (plan ()) true)
    save folder "original" record draws
    fit (bind (planWith 2 true id) true) ||> save folder "two-chains"
    fit (bind (planWith 4 false id) false) ||> save folder "no-grid"
    let unnamed = planWith 4 true _.WithUnknownStreams()
    fitElsewhere (bind unnamed true) (observed false) ||> save folder "unknown"
    let threeStreams = planWith 4 true _.WithStreams(RandomStreamOperation.BayesianFit, 3)
    fitElsewhere (bind threeStreams true) (observed false) ||> save folder unverified

let private checkOutcomes case (record: RunRecord) =
    Assert.Equal((if case.Block.IsNone then RunStatus.Succeeded else RunStatus.Partial), record.Status)
    Assert.True(record.MethodSucceeded "wald")

    match case.Block with
    | None -> ()
    | Some code ->
        let outcome = record.Outcomes |> Seq.find (fun outcome -> outcome.MethodId = "nuts")
        Assert.Equal(MethodStatus.Blocked, outcome.Status)
        Assert.StartsWith($"{code}: ", outcome.Reason, StringComparison.Ordinal)
        Assert.Null outcome.Streams

let private checkWald case (earlier: RunRecord) (later: RunRecord) =
    let comparison = FrequentistComparison.Independent(earlier, later, "wald", effect)
    Assert.Equal<RunIssueCode>(case.WaldIssues, comparison.Issues |> Seq.map _.Code)
    Assert.Equal(earlier.Effect("wald", effect), comparison.OriginalEffect)
    Assert.Equal(later.Effect("wald", effect), comparison.ReplicationEffect)

    match comparison.Change with
    | null -> Assert.False case.HasWaldChange
    | change ->
        Assert.True case.HasWaldChange

        // R gives the change of the two studies. See ReferenceValues/README.md in the C# test project.
        if case.Cells[0].Trials = 20 then
            let expected = reference "wald-change"
            Assert.Equal(expected[0], change.Estimate, 1e-7)
            Assert.Equal(expected[2], change.Lower, 1e-7)
            Assert.Equal(expected[3], change.Upper, 1e-7)

// Every pair of draws counts, whatever their positions. Sort them all, which the library does not do.
let private checkProduct first second (change: ReportedEffect) =
    let pairs = Array.allPairs second first |> Array.map (fun (y, x) -> y - x) |> Array.sort
    let quantile p = Stats.Quantile<float>(ReadOnlySpan<float> pairs, p)
    Assert.Equal(Array.average pairs, change.Estimate, 1e-12)
    Assert.Equal(quantile 0.025, change.Lower, 1e-12)
    Assert.Equal(quantile 0.975, change.Upper, 1e-12)
    let found, positive = change.Details.TryGetNumber "probabilityPositive"
    Assert.True found
    let above = pairs |> Array.filter (fun value -> value > 0.) |> Array.length
    Assert.Equal(float above / float pairs.Length, positive, 1e-12)

let private saveReplications folder =
    let plan = using (File.OpenRead(Path.Combine(folder, "study.plan.json"))) AnalysisPlan.Load

    for case in cases do
        let earlier = loadRecord folder case.Earlier

        let request =
            match case.Name with
            | "unlinked" -> RunRequest.Original case.Seed
            | "shared-chains" ->
                RunRequest
                    .Replicate(earlier, case.Seed, "Other schools")
                    .WithPlanChange(PlanChangeKind.PlannedAmendment, "Two chains cannot show whether they agree.")
            | _ -> RunRequest.Replicate(earlier, case.Seed, "Other schools")

        let request = if isNull earlier.Request.ExpectedGrid then request else request.WithExpectedGrid(grid case.Cells)

        let plan =
            match case.Earlier with
            | "original"
            | "two-chains" -> plan
            | _ -> earlier.Plan

        let bound = plan.Bind(data "replication" case.Cells, request)
        let isSuspected = bound.Notes |> Seq.exists (fun note -> note.Code = RunIssueCode.SuspectedReuse)
        Assert.Equal(List.contains RunIssueCode.SuspectedReuse case.WaldIssues, isSuspected)
        let record, draws = if case.Earlier = unverified then fitElsewhere bound case.Cells else fit bound
        checkOutcomes case record
        checkWald case earlier record
        Assert.Equal(case.Block.IsSome, isNull draws)
        save folder case.Name record draws

/// Does the steps that another process does if the tests share a folder.
let private saveEarlierSteps folder steps =
    if (sharedFolder ()).IsNone then
        for step in steps do
            step folder

[<Fact>]
let Original () = inFolder saveOriginals

[<Fact>]
let Replicate () =
    inFolder (fun folder ->
        saveEarlierSteps folder [ saveOriginals ]
        saveReplications folder)

[<Fact>]
[<Trait("Tier", "Slow")>]
let Verify () =
    inFolder (fun folder ->
        saveEarlierSteps folder [ saveOriginals; saveReplications ]

        // The same plan has the same bytes, whichever language wrote it.
        use expected = new MemoryStream()
        (plan ()).Save expected
        Assert.Equal<byte>(expected.ToArray(), File.ReadAllBytes(Path.Combine(folder, "study.plan.json")))

        let other = loadDraws folder "independent"

        for case in cases do
            let earlier = loadRecord folder case.Earlier
            let later = loadRecord folder case.Name
            checkOutcomes case later
            checkWald case earlier later

            // A blocked method has no draws, but a file can be left from another run.
            let first = loadDraws folder case.Earlier
            let second = if case.Block.IsNone then loadDraws folder case.Name else other
            let comparison = BayesianComparison.Independent(earlier, first, later, second, "nuts", effect)
            Assert.Equal<RunIssueCode>(case.NutsIssues, comparison.Issues |> Seq.map _.Code)
            Assert.Equal(earlier.Effect("nuts", effect), comparison.OriginalEffect)
            Assert.Equal(case.Block.IsSome, isNull comparison.ReplicationEffect)

            match comparison.Change with
            | null -> Assert.False case.HasNutsChange
            | change ->
                Assert.True case.HasNutsChange
                checkProduct (estimands first) (estimands second) change

            // Another run of the same study has the same outcomes, and stops for the same reasons.
            let again = later.Plan.Bind(data "replication" case.Cells, RunRequest.Replay later)
            let replay, draws = if case.Earlier = unverified then fitElsewhere again case.Cells else fit again
            checkOutcomes case replay
            let reasons (record: RunRecord) = record.Outcomes |> Seq.map _.Reason |> Seq.toArray
            Assert.Equal<string | null>(reasons later, reasons replay)

            let results =
                later.Outcomes
                |> Seq.map (fun outcome ->
                    if outcome.Status = MethodStatus.Succeeded then ReplayResult.Match else ReplayResult.Inconclusive)

            Assert.Equal<ReplayResult>(results, ReplayComparison.Compare(later, replay).Methods |> Seq.map _.Result)

            match draws with
            | null -> Assert.True case.Block.IsSome
            | draws -> Assert.Equal<float>(estimands second, estimands draws)

        // A copy of the first study is not the first study, even under its name.
        let original = loadRecord folder "original"
        let check cells = original.Plan.Check(data "original" cells, RunRequest.Replay original)
        Assert.True((check (observed false)).IsValid)
        Assert.Equal(RunIssueCode.ReplayRowsChanged, (Assert.Single (check copied).Issues).Code))

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("Axiotypic.Statistics.Bayesian.Tests", "Axiotypic.Statistics.Bayesian.FSharp.Tests")>]
[<InlineData("Axiotypic.Statistics.Bayesian.FSharp.Tests", "Axiotypic.Statistics.Bayesian.Tests")>]
let ``a study of one language is replicated in the other and both agree in new processes``
    (first: string)
    (second: string)
    =
    task {
        let folder = Directory.CreateTempSubdirectory "axiotypic-replication-"
        let hidden = Directory.CreateTempSubdirectory "axiotypic-draws-"

        // The second analyst gets the plan and the records of the first study, and not its draws.
        let move (source: DirectoryInfo) (target: DirectoryInfo) =
            for file in source.GetFiles "*.posterior" do
                file.MoveTo(Path.Combine(target.FullName, file.Name))

        try
            do! run first "ReplicationExchangeTests.Original" folder.FullName
            move folder hidden
            Assert.Equal(5, hidden.GetFiles().Length)
            do! run second "ReplicationExchangeTests.Replicate" folder.FullName
            move hidden folder
            do! run first "ReplicationExchangeTests.Verify" folder.FullName
            do! run second "ReplicationExchangeTests.Verify" folder.FullName
        finally
            folder.Delete true
            hidden.Delete true
    }
