#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// A new child joins a study. What do the first three tests tell us about their expected score at 60 months?
open System
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
open Axiotypic.Statistics.Modeling

type Test = { Child: int; Age: int; Score: int }

let questions = 40
let children = 60
let random = Random 1
let share age standing = 1. / (1. + exp (2. - 0.06 * float (age - 24) - 0.8 * standing))

let simulate child age standing =
    let p = share age standing
    let mutable score = 0
    for _ in 1..questions do
        if random.NextDouble() < p then score <- score + 1
    { Child = child; Age = age; Score = score }

let visitsFor child =
    let standing = sqrt (-2. * log (1. - random.NextDouble())) * cos (2. * Math.PI * random.NextDouble())
    let first = random.Next(24, 49)
    Array.init 3 (fun visit -> simulate child (first + 12 * visit) standing)

let study = Array.init children visitsFor |> Array.concat

let probability (start: Expr) (growth: Expr) (level: Expr) (tests: Test array) =
    let elapsed = tests |> Array.map (fun test -> float (test.Age - 24))
    Functions.Logistic(start + growth * Expr.Constant(ReadOnlySpan<float> elapsed) + level)

let counts (tests: Test array) =
    let scores = tests |> Array.map _.Score
    Response.Binomial(ReadOnlySpan<int> scores, questions)

let fit (tests: Test array) (count: int) seed =
    let model =
        bayes {
            let! start = parameter "start" (Normal(-1., 1.5))
            let! growth = parameter "growth" (HalfNormal 0.1)
            let! spread = parameter "spread" (HalfNormal 1.)

            // All visits to the same child share one standing. Growth per month is common to all children.
            let! standing = parameterOn "standing" (Dimension("child", count)) (Normal(0., 1.))
            let child = tests |> Array.map _.Child
            let byVisit = Functions.Gather(standing, ReadOnlySpan<int> child)
            let p = probability start growth (spread * byVisit) tests
            do! observeSuccesses "score" (Binomial p) (counts tests)
            let at60 = float questions * Functions.Logistic(start + growth * 36. + spread * standing)
            let! _ = deterministic "at60" at60
            return ()
        }
        |> build
    model.Sample(NutsOptions(seed, Chains = 4, Warmup = 1000, Draws = 1000, TargetAcceptance = 0.9))

let predict (population: Posterior) (tests: Test array) =
    let next = population.BeginUpdate()
    let start = next.Fitted "start"
    let growth = next.Fitted "growth"
    let standing = next.Parameter("newStanding", Normal(0., 1.))
    let level = next.Fitted "spread" * standing
    if tests.Length > 0 then
        let p = probability start growth level tests
        next.Observe("score", Binomial p, counts tests)

    // Draw ten possible standings per population draw. The observed scores give more weight to plausible ones.
    let at60 = float questions * Functions.Logistic(start + growth * 36. + level)
    next.Deterministic("at60", at60) |> ignore
    next.Update(drawsEach = 10, seed = Nullable 1UL)

// A later analysis needs the joint population draws, without the 60 individual standings.
let original = fit study children 1UL
let population = original.Keep("start", "growth", "spread")

let loaded =
    use file = new MemoryStream()
    population.Save file
    file.Position <- 0L
    ParameterDraws.Load<Posterior> file

let visits = [| 30; 42; 54 |] |> Array.map (fun age -> simulate children age 1.2)
let truth = float questions * share 60 1.2
let estimates = ResizeArray<string * ElementSummary * float>()

let rows (draws: DrawSet) = List.ofSeq (draws.Summary())
let mutable same = rows population = rows loaded

for count in 0..3 do
    // Each row uses all tests so far, starting from the same population. No test is counted twice.
    let observed = Array.take count visits
    let before = predict population observed
    let updated = predict loaded observed
    same <- same && rows before = rows updated && before.UpdateDiagnostics = updated.UpdateDiagnostics
    let k = if count = 0 then nan else updated.UpdateDiagnostics.WeightCheck.ParetoK
    estimates.Add(string count, updated["at60"].Summary(), k)

let refit = fit (Array.append study visits) (children + 1) 2UL
estimates.Add("refit", refit["at60"].Summary children, nan)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat
        $"New scores: {visits[0].Score} {visits[1].Score} {visits[2].Score}. True mean at 60 months: {truth:F1}"
    // Large Pareto k warns that too few proposals carry the weight. Compare with a joint fit using all the data.
    page.WriteTable(
        estimates,
        ContentColumn("Tests", fun (label, _, _) -> label),
        ContentColumn("Mean", (fun (_, row, _) -> row.Mean), Format = "F4"),
        ContentColumn("SD", (fun (_, row, _) -> row.StandardDeviation), Format = "F4"),
        ContentColumn("5%", (fun (_, row, _) -> row.Lower), Format = "F4"),
        ContentColumn("95%", (fun (_, row, _) -> row.Upper), Format = "F4"),
        ContentColumn("ESS", (fun (_, row, _) -> row.EffectiveSampleSize), Format = "F0"),
        ContentColumn("Pareto k", (fun (_, _, k) -> k), Format = "F2")
    )
    page.WriteLineFormat $"Divergences in study and refit: {original.Divergences} {refit.Divergences}"
    page.WriteLineFormat $"Same answers from the saved file: {same}"
