#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// How much does the answer depend on the prior, and what did we try to find out?
open System
open System.Globalization
open System.IO
open Axiotypic.Content
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Modeling.Plans

let effect = "B-A-at-12"
let nuts = "nuts"
let rows = Path.Combine(__SOURCE_DIRECTORY__, "..", "Replication", "bundle", "original.csv")
let page = new ConsoleContentWriter(Console.Out)

let create folder name = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, FileAccess.Write)

let loadPlan folder name =
    use file = File.OpenRead(Path.Combine(folder, name + ".plan.json"))
    AnalysisPlan.Load file

let loadRecord folder name =
    use file = File.OpenRead(Path.Combine(folder, name + ".run"))
    RunRecord.Load file

let names folder (ending: string) =
    Directory.GetFiles(folder, "*" + ending)
    |> Array.map (fun path -> (nonNull (Path.GetFileName path)).Replace(ending, ""))
    |> Array.sortWith (fun first second -> String.CompareOrdinal(first, second))

let readStudy folder =
    let lines = File.ReadAllLines(Path.Combine(folder, "rows.csv"))
    let rows = lines[1..] |> Array.map _.Split(',')

    match rows |> Array.tryFindIndex (fun row -> row.Length <> 5) with
    | Some index -> raise (FormatException $"Line {index + 2} of rows.csv has {rows[index].Length} values, not 5.")
    | None -> ()

    let frame = DataFrame()
    frame.Add(Series.Create(rows |> Array.map (fun row -> row[0]), name = "cell"))
    frame.Add(Series.Create(rows |> Array.map (fun row -> float row[1]), name = "age"))
    frame.Add(Series.Create(rows |> Array.map (fun row -> row[2]), name = "group"))
    frame.Add(Series.Create(rows |> Array.map (fun row -> int row[3]), name = "successes"))
    frame.Add(Series.Create(rows |> Array.map (fun row -> int row[4]), name = "trials"))
    StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year")

let makePlan id priorScale draws =
    let age = Formula.Continuous<float>("age", Center.At 10.)
    let group = Formula.Categorical("group", Coding.Treatment "A", [| "A"; "B"; "C" |])
    let at12 = Profile.Empty.With("age", 12.)
    let recipe = NutsRecipe(Chains = 4, Warmup = 1000, Draws = draws)

    AnalysisPlan
        .Create(id, Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
        .WithUnit("age", "year")
        .WithSample(SampleRule.RequireComplete "cell")
        .WithEstimand(Estimand.LogOddsRatio(effect, at12.With("group", "B"), at12.With("group", "A")))
        .WithMethod(BayesianLogit.Plan(nuts, CoefficientPrior.IndependentNormal(0., priorScale), recipe, 0.95, effect))

let record (bound: BoundAnalysis) (result: BayesianLogitResult) =
    let run = bound.StartRun()
    run.Record result.Outcome
    run.Finish()

let fitAndSave folder (plan: AnalysisPlan) request =
    let bound = plan.Bind(readStudy folder, request)
    let saved = record bound (BayesianLogit.Run(bound, nuts))
    using (create folder (plan.Id + ".run")) (fun file -> saved.Save file)
    saved

// Before anyone fits the study, write down the main analysis and the two other priors to try.
let declare folder =
    Directory.CreateDirectory folder |> ignore
    File.Copy(rows, Path.Combine(folder, "rows.csv"))

    for plan in
        [
            makePlan "prior-1" 1. 2000
            makePlan "prior-0.5" 0.5 2000

            // This plan has a mistake, which nobody sees yet. It should ask for 2,000 draws.
            makePlan "prior-2" 2. 200_000_000
        ] do
        using (create folder (plan.Id + ".plan.json")) (fun file -> plan.Save file)

    0

// Fit the three plans as they are. Each of the other two names the main analysis as the run that it follows.
let fitDeclared folder =
    let main = fitAndSave folder (loadPlan folder "prior-1") (RunRequest.Original 4101UL)

    for name, seed, reason in
        [
            "prior-0.5", 4102UL, "To see whether a narrower prior changes the answer"
            "prior-2", 4103UL, "To see whether a wider prior changes the answer"
        ] do
        RunRequest.Reanalyze(main, seed, AnalysisKind.Planned, reason)
        |> fitAndSave folder (loadPlan folder name)
        |> ignore

    0

// Two more fits, which someone chose after they saw the results. Neither was planned, so neither says that it was.
let explore folder =
    let again =
        RunRequest.Reanalyze(
            loadRecord folder "prior-2",
            4104UL,
            AnalysisKind.Exploratory,
            "The declared plan asked for too many draws by mistake. The prior is the declared one"
        )
        |> fitAndSave folder (makePlan "prior-2-again" 2. 2000)

    RunRequest.Reanalyze(
        again,
        4105UL,
        AnalysisKind.Exploratory,
        "The estimate still grew when the scale went from 1 to 2"
    )
    |> fitAndSave folder (makePlan "prior-4" 4. 2000)
    |> ignore

    0

let readScale (plan: AnalysisPlan) =
    match plan.Methods[0].Settings.TryGetNumber "priorStandardDeviation" with
    | true, scale -> Nullable scale
    | _ -> Nullable()

/// Finds each attempt that did not use its declared plan, and each declared plan without an attempt.
// A history cannot know about an attempt that nobody gave it. The declared plans show which attempts there must be.
let checkDeclared folder (history: StudyHistory) =
    let declared = names folder ".plan.json" |> Array.map (loadPlan folder)

    let isPlanned (attempt: StudyAttempt) =
        match Option.ofObj attempt.Record.Request.Reanalyzed with
        | Some link -> link.Kind = AnalysisKind.Planned
        | None -> true

    let planned = history.Attempts |> Seq.filter isPlanned |> List.ofSeq

    let repeated = declared |> Array.countBy _.Id |> Array.filter (fun (_, count) -> count > 1) |> Array.map fst

    [
        for name in repeated do
            $"More than one declared plan has the name {name}."

        for attempt in planned do
            let plan = attempt.Record.Plan

            match declared |> Array.tryFind (fun expected -> expected.Id = plan.Id) with
            | None -> $"Attempt {attempt.Number} was planned, but no declared plan has the name {plan.Id}."
            | Some _ when Array.contains plan.Id repeated -> ()
            | Some expected ->
                match List.ofSeq (PlanDifference.Find(expected, plan)) with
                | difference :: _ -> $"Attempt {attempt.Number} did not use the declared plan {plan.Id}. {difference}"
                | [] -> ()

        for plan in declared do
            if not (planned |> List.exists (fun attempt -> attempt.Record.Plan.Id = plan.Id)) then
                $"There is no run of the declared plan {plan.Id}."
    ]

let showEstimates (history: StudyHistory) =
    let comparison = history.Compare effect

    let readKind (item: AttemptedEstimate) =
        match Option.ofObj item.Attempt.Record.Request.Reanalyzed with
        | Some link -> string link.Kind
        | None -> "First run"

    let readCheck (item: AttemptedEstimate) =
        match item.Attempt.Record.Outcomes[0].Details.TryGetText "samplingCheck" with
        | true, status -> status
        | _ -> "no draws"

    let readError (effect: ReportedEffect) =
        match effect.Details.TryGetNumber "estimateSimulationError" with
        | true, error -> Nullable error
        | _ -> Nullable()

    // An attempt with no answer leaves the cell empty.
    let number heading format (read: ReportedEffect -> Nullable<float>) =
        let value (item: AttemptedEstimate) =
            match Option.ofObj item.Effect with
            | Some effect -> read effect
            | None -> Nullable()

        ContentColumn<AttemptedEstimate>(heading, (fun item -> value item), Format = format)

    page.WriteHeading(1, "Estimates")
    page.WriteLine $"Question: {effect}, a log odds ratio."

    page.WriteTable(
        comparison.Estimates,
        ContentColumn("Attempt", _.Attempt.Number),
        ContentColumn("Prior scale", fun item -> readScale item.Attempt.Record.Plan),
        ContentColumn("Kind", fun item -> readKind item),
        ContentColumn("Sampling check", fun item -> readCheck item),
        number "Estimate" "F3" (fun effect -> Nullable effect.Estimate),
        number "Lower" "F3" (fun effect -> Nullable effect.Lower),
        number "Upper" "F3" (fun effect -> Nullable effect.Upper),
        number "Level" null (fun effect -> Nullable effect.Level),
        number "Simulation error" "F3" readError
    )

    for issue in Seq.append (comparison.Estimates |> Seq.choose (fun item -> Option.ofObj item.Issue)) comparison.Notes do
        page.WriteLine $"{issue.Code}: {issue.Message}"

// Another processor can round differently and send a chain along another path. Allow for that as for another seed.
let findTolerance (record: RunRecord) =
    let details = record.Effect(nuts, effect).Details

    [ "estimateSimulationError"; "lowerSimulationError"; "upperSimulationError" ]
    |> List.map (fun name ->
        match details.TryGetNumber name with
        | true, error -> 5. * error
        | _ -> 0.)
    |> List.max

/// Shows how the main analysis answers small changes. Returns what stops it.
// A record has no draws. Fit the main analysis again from its rows, and check that it gives the recorded answer.
let measureSensitivity folder (main: RunRecord) =
    let data = readStudy folder
    let request = RunRequest.Replay main

    if not (main.Plan.Check(data, request).IsValid) then
        [ "The rows do not fit the record of the first run." ]
    else
        let bound = main.Plan.Bind(data, request)
        let result = BayesianLogit.Run(bound, nuts)
        let replay = ReplayComparison.Compare(main, record bound result, findTolerance main)

        if replay.Methods[0].Result <> ReplayResult.Match then
            [ "The first run gives another answer now than in its record." ]
        else
            let sensitivity = result.Sensitivity()
            let scale = readScale main.Plan
            let priorScale part power =
                if part = "Prior" && scale.HasValue then Nullable(scale.Value / sqrt power) else scale

            let check (draws: UpdatedPosterior) =
                if draws.UpdateDiagnostics.WeightCheck.Passed then "passed" else "failed"

            page.WriteHeading(1, "Small changes to the first run")
            page.WriteLine "Each row gives the draws of the first run new weights. Nothing is fitted again."

            page.WriteTable(
                [
                    "Prior", 0.99, sensitivity.WeakerPrior
                    "Prior", 1.01, sensitivity.StrongerPrior
                    "Likelihood", 0.99, sensitivity.WeakerLikelihood
                    "Likelihood", 1.01, sensitivity.StrongerLikelihood
                ],
                ContentColumn("Part", fun (part, _, _) -> part),
                ContentColumn("Power", (fun (_, power, _) -> power), Format = "F2"),
                ContentColumn("Prior scale", (fun (part, power, _) -> priorScale part power), Format = "F3"),
                ContentColumn("Weight check", fun (_, _, draws) -> check draws),
                ContentColumn("Estimate", (fun (_, _, draws) -> draws["estimands"].Summary(0).Mean), Format = "F3")
            )

            let found = sensitivity.Quantities |> Seq.find (fun quantity -> quantity.Variable.Name = "estimands")

            page.WriteLine(
                $"Sensitivity to the prior: {found.Prior:F3}. "
                + $"Sensitivity to the likelihood: {found.Likelihood:F3}."
            )

            []

let showSensitivity folder (main: RunRecord) =
    if main.MethodSucceeded nuts then
        measureSensitivity folder main
    else
        [ "The first run gave no estimate, so it has no sensitivity." ]

// Read every record, check that they belong together, and set the refits beside small changes to the main analysis.
let report folder =
    let problems = ResizeArray<string>()

    try
        let history = StudyHistory.Create(names folder ".run" |> Array.map (loadRecord folder))
        page.WriteHeading(1, "Attempts")
        page.WriteLine history
        problems.AddRange(checkDeclared folder history)
        showEstimates history
        problems.AddRange(showSensitivity folder history.Primary.Record)
    with
    | :? ArgumentException
    | :? FormatException
    | :? OverflowException
    | :? IOException as error -> problems.Add error.Message

    page.WriteHeading(1, "Result")

    for problem in problems do
        page.WriteLine problem

    page.WriteLine(if problems.Count = 0 then "Verified." else "Not verified.")
    if problems.Count = 0 then 0 else 1

let runAll () =
    let folder = Directory.CreateTempSubdirectory("prior-scales-").FullName

    try
        declare folder + fitDeclared folder + explore folder + report folder
    finally
        Directory.Delete(folder, recursive = true)

let code =
    match fsi.CommandLineArgs[1..] with
    | [| "declare"; folder |] -> declare folder
    | [| "fit"; folder |] -> fitDeclared folder
    | [| "explore"; folder |] -> explore folder
    | [| "report"; folder |] -> report folder
    | [||] -> runAll ()
    | _ -> invalidArg "args" "Use declare FOLDER, fit FOLDER, explore FOLDER, report FOLDER or no arguments."

page.Dispose()
exit code
