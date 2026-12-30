#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../BuildRegression.fs"
#load "../References.fsx"

#r "Axiotypic.Statistics.Regression.dll"

// Does group B still do better than group A when other people repeat the study?
open System
open System.Globalization
open System.IO
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans
open Axiotypic.Statistics.Regression

let effect = "B-A-at-12"
let wald = "wald"
let nuts = "nuts"
let supplied = Path.Combine(__SOURCE_DIRECTORY__, "bundle")
let page = new ConsoleContentWriter(Console.Out)

let create folder name = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write)

let loadPlan folder =
    use file = File.OpenRead(Path.Combine(folder, "study.plan.json"))
    AnalysisPlan.Load file

let loadRecord folder study =
    use file = File.OpenRead(Path.Combine(folder, study + ".run"))
    RunRecord.Load file

// A failed or blocked method has no draws of its own. A file with that name is left from another run.
let loadDraws folder study (record: RunRecord) : Posterior | null =
    let path = Path.Combine(folder, study + ".posterior")
    if record.MethodSucceeded nuts && File.Exists path then
        use file = File.OpenRead path
        ParameterDraws.Load<Posterior> file
    else
        null

let readStudy folder study =
    let rows = File.ReadAllLines(Path.Combine(folder, study + ".csv")) |> Array.skip 1 |> Array.map _.Split(',')

    let frame = DataFrame()
    frame.Add(Series.Create(rows |> Array.map (fun row -> row[0]), name = "cell"))
    frame.Add(Series.Create(rows |> Array.map (fun row -> float row[1]), name = "age"))
    frame.Add(Series.Create(rows |> Array.map (fun row -> row[2]), name = "group"))
    frame.Add(Series.Create(rows |> Array.map (fun row -> int row[3]), name = "successes"))
    frame.Add(Series.Create(rows |> Array.map (fun row -> int row[4]), name = "trials"))
    StudyData.FromFrame(study, "v1", frame).WithUnit("age", "year")

let fit (bound: BoundAnalysis) =
    let run = bound.StartRun()
    run.Record(WaldLogit.Run(bound, wald).Outcome)
    let sampled = BayesianLogit.Run(bound, nuts)
    run.Record sampled.Outcome
    run.Finish(), Option.ofObj sampled.Posterior

let runAndSave folder study (plan: AnalysisPlan) request =
    let record, posterior = fit (plan.Bind(readStudy folder study, request))
    using (create folder (study + ".run")) (fun file -> record.Save file)

    // The comparison needs only the draws of the estimands.
    posterior
    |> Option.iter (fun draws ->
        using (create folder (study + ".posterior")) (fun file -> draws.Keep("estimands").Save file))

    page.WriteLine $"{study}: {record.Status}"
    for outcome in record.Outcomes do
        if not (isNull outcome.Reason) then page.WriteLine $"{outcome.MethodId}: {outcome.Status}. {outcome.Reason}"

    0

// The first analyst writes down the question and both methods, then fits the first study.
let runOriginal folder =
    let age = Formula.Continuous<float>("age", Center.At 10.)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let at12 = Profile.Empty.With("age", 12.)

    let plan =
        AnalysisPlan
            .Create("task-success", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
            .WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
            .WithEstimand(Estimand.LogOddsRatio(effect, at12.With("group", "B"), at12.With("group", "A")))
            .WithMethod(WaldLogit.Plan(wald, CountFitOptions(MaxIterations = 50, Tolerance = 1e-9), 0.95, effect))
            .WithMethod(
                BayesianLogit.Plan(
                    nuts,
                    CoefficientPrior.IndependentNormal(0., 1.),
                    NutsRecipe(Chains = 4, Warmup = 1000, Draws = 2000),
                    0.95,
                    effect
                )
            )

    Directory.CreateDirectory folder |> ignore
    using (create folder "study.plan.json") (fun file -> plan.Save file)
    File.Copy(Path.Combine(supplied, "original.csv"), Path.Combine(folder, "original.csv"))
    let grid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 8.; 10.; 12. |], 10)
    runAndSave folder "original" plan (RunRequest.Original(4101UL).WithExpectedGrid grid)

// The second analyst has the plan and the first record. The new fit never sees the draws of the first study.
let replicate folder seed =
    let original = loadRecord folder "original"
    File.Copy(Path.Combine(supplied, "replication.csv"), Path.Combine(folder, "replication.csv"))
    let grid = BinomialGrid.Create([| "A"; "B"; "C" |], [| 10.; 12.; 14. |], 20)

    let request =
        RunRequest.Replicate(original, seed, "Synthetic studies with separate trials in each cell").WithExpectedGrid
            grid

    runAndSave folder "replication" (loadPlan folder) request

// Another processor can round differently and send a chain along another path. Allow for that as for another seed.
let findTolerance (outcome: MethodOutcome) =
    if outcome.MethodId <> nuts || outcome.Status <> MethodStatus.Succeeded then
        1e-9
    else
        [ "estimateSimulationError"; "lowerSimulationError"; "upperSimulationError" ]
        |> List.map (fun name ->
            match outcome.Effects[0].Details.TryGetNumber name with
            | true, error -> 5. * error
            | _ -> 0.)
        |> List.max

/// Fits a study again from its rows and returns what does not agree with the record.
let replay folder study (record: RunRecord) =
    let data = readStudy folder study
    let request = RunRequest.Replay record
    let check = record.Plan.Check(data, request)

    if not check.IsValid then
        for issue in check.Issues do
            if issue.IsBlocking then page.WriteLine $"{issue.Code}: {issue.Message}"

        [ $"The rows of the {study} do not fit its record." ]
    else
        // With a grid, the plan refuses a study with a missing cell or another number of trials.
        page.WriteLine(
            if isNull request.ExpectedGrid then
                "The plan has no grid, so nothing checks for a missing row."
            else
                "The rows fill the grid of the study. None is left out."
        )

        let again, _ = fit (record.Plan.Bind(data, request))

        [
            for outcome in record.Outcomes do
                let tolerance = findTolerance outcome

                let method =
                    ReplayComparison.Compare(record, again, tolerance).Methods
                    |> Seq.find (fun method -> method.MethodId = outcome.MethodId)

                // A method that gave no estimate has nothing to compare. It must stop again for the same reason.
                let isRepeated =
                    if outcome.Status = MethodStatus.Succeeded then
                        method.Result = ReplayResult.Match
                    else
                        outcome.Status = method.Replay.Status && outcome.Reason = method.Replay.Reason

                let result =
                    if not isRepeated then "not repeated"
                    elif outcome.Status <> MethodStatus.Succeeded then "repeated"
                    elif method.Effects |> Seq.forall (fun effect -> effect.LargestDifference = 0.) then "repeated exactly"
                    else "repeated within " + tolerance.ToString("G2", CultureInfo.InvariantCulture)

                page.WriteLine $"{outcome.MethodId}: {outcome.Status}, {result}"

                match outcome.Details.TryGetText "samplingCheck" with
                | true, status -> page.WriteLine $"{outcome.MethodId} sampling check: {status}"
                | _ -> ()

                if not isRepeated then $"The replay of {outcome.MethodId} for the {study} differs from its record."
        ]

// Anyone with the folder can fit both studies again, check the draws against the records and read the change.
let verify folder =
    let plan = loadPlan folder
    let original = loadRecord folder "original"
    let replication = loadRecord folder "replication"
    let problems = ResizeArray<string>()

    if PlanDifference.Find(plan, original.Plan).Count > 0 then
        problems.Add "The plan in the folder is not the plan of the original study."

    page.WriteLine $"Question: {effect}, a log odds ratio, from the plan {plan.Id}"

    for study, record in [ "original", original; "replication", replication ] do
        page.WriteHeading(1, RichText.FromString study)
        page.WriteLine $"{record.RowCount} rows, seed {record.Request.Seed}, {record.Status}"

        // A file from another run can have this name, so look at the record first.
        let draws =
            if not (record.MethodSucceeded nuts) then "none"
            elif File.Exists(Path.Combine(folder, study + ".posterior")) then study + ".posterior"
            else "missing"

        page.WriteLine $"Rows: {study}.csv. Draws: {draws}."
        problems.AddRange(replay folder study record)

    let frequentist = FrequentistComparison.Independent(original, replication, wald, effect)

    let bayesian =
        BayesianComparison.Independent(
            original,
            loadDraws folder "original" original,
            replication,
            loadDraws folder "replication" replication,
            nuts,
            effect
        )

    let changes = [ wald, frequentist.Change, frequentist.Issues; nuts, bayesian.Change, bayesian.Issues ]

    // Other issues hold back a change for a sound reason. These say that the files do not belong together.
    for method, _, issues in changes do
        let isBroken (issue: RunIssue) =
            match issue.Code with
            | RunIssueCode.NotAReplication
            | RunIssueCode.DrawsUnavailable
            | RunIssueCode.EstimateNotComparable -> true
            | _ -> false

        if Seq.exists isBroken issues then problems.Add $"The files do not support a change for {method}."

    let estimates =
        [
            for study, record in [ "original", original; "replication", replication ] do
                for outcome in record.Outcomes do
                    if outcome.Status = MethodStatus.Succeeded then
                        study, outcome.MethodId, record.Effect(outcome.MethodId, effect)
            for method, change, _ in changes do
                match Option.ofObj change with
                | Some change -> "change", method, change
                | None -> ()
        ]

    let simulationError (effect: ReportedEffect) =
        match effect.Details.TryGetNumber "estimateSimulationError" with
        | true, error -> Nullable error
        | _ -> Nullable()

    page.WriteHeading(1, "Estimates")
    page.WriteLine "The change is the replication minus the original. Each interval has a level of 95%."

    page.WriteTable(
        estimates,
        ContentColumn("Study", fun (study, _, _) -> study),
        ContentColumn("Method", fun (_, method, _) -> method),
        ContentColumn("Estimate", (fun (_, _, effect) -> effect.Estimate), Format = "F3"),
        ContentColumn("Lower", (fun (_, _, effect) -> effect.Lower), Format = "F3"),
        ContentColumn("Upper", (fun (_, _, effect) -> effect.Upper), Format = "F3"),
        ContentColumn("Simulation error", (fun (_, _, effect) -> simulationError effect), Format = "F3")
    )

    for method, _, issues in changes do
        for issue in issues do
            page.WriteLine $"{method}, {issue.Code}: {issue.Message}"

    let evidence =
        match Option.ofObj replication.Request.Parent with
        | Some parent -> parent.Evidence
        | None -> "not stated"

    page.WriteLine $"Differences between the plans: {PlanDifference.Find(original.Plan, replication.Plan).Count}"
    page.WriteLine $"Why the studies are independent: {evidence}"
    page.WriteHeading(1, "Result")

    for problem in problems do
        page.WriteLine problem

    page.WriteLine(if problems.Count = 0 then "Verified." else "Not verified.")
    if problems.Count = 0 then 0 else 1

let code =
    match fsi.CommandLineArgs[1..] with
    | [| "original"; folder |] -> runOriginal folder
    | [| "replicate"; folder |] -> replicate folder 9203UL
    | [| "replicate"; folder; seed |] -> replicate folder (UInt64.Parse(seed, CultureInfo.InvariantCulture))
    | [| "verify"; folder |] -> verify folder
    | [||] -> verify supplied
    | _ -> invalidArg "args" "Use original FOLDER, replicate FOLDER [SEED], verify FOLDER or no arguments."

page.Dispose()
exit code
