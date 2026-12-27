#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fs"
#load "../References.fsx"

// Twenty batches of ten trials come from process A or B. How many more successes should we expect in a batch from B?
//
// Two models can reproduce how much the batches vary and still disagree about the processes. Fit them to one set of
// counts under two sets of labels, and see which model predicts a batch better each time.
open System
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Axiotypic.Modeling

/// One batch and its process in each experiment.
type Batch = { Key: string; Successes: int; Trials: int; Original: char; Balanced: char }

/// What we decide before a fit. Average says whether the model may enter an average of models.
type Plan = { Number: int; Model: string; Purpose: string; Priors: string; Average: bool }

/// Shares of simulated datasets in each tail, and the mean absolute gap in simulated counts.
type Check = { Spread: float; GapAtLeast: float; GapAtMost: float; MeanGap: float }

/// The signed difference in expected counts, B minus A.
type Estimate =
    /// The model has no way to express a difference.
    | StructuralZero
    /// A posterior mean with a 90% interval.
    | Sampled of mean: float * lower: float * upper: float
    /// There is no estimate to report.
    | Unavailable of reason: string

/// The worst value of each diagnostic across chains and parameters.
type Sampling =
    { Divergences: int; DepthHits: int; RHat: float; BulkEss: float; TailEss: float; Ebfmi: float; Passed: bool }

/// Everything to keep about one attempt, including one that failed.
type Attempt =
    {
        Plan: Plan
        Seed: uint64
        Prior: Check
        Posterior: Check option
        Sampling: Sampling
        Difference: Estimate
        Score: PredictiveScore option
    }

let simulations = 8000

// Made-up counts. Only the labels differ between the two experiments. The balanced labels put complementary counts,
// such as one and nine successes, in the same process.
let batches =
    [
        "b01", 1, 'A', 'A'
        "b02", 1, 'A', 'B'
        "b03", 2, 'A', 'A'
        "b04", 2, 'A', 'B'
        "b05", 2, 'A', 'A'
        "b06", 3, 'A', 'B'
        "b07", 3, 'A', 'A'
        "b08", 4, 'A', 'B'
        "b09", 5, 'A', 'A'
        "b10", 5, 'A', 'B'
        "b11", 5, 'B', 'B'
        "b12", 5, 'B', 'A'
        "b13", 6, 'B', 'B'
        "b14", 7, 'B', 'A'
        "b15", 7, 'B', 'B'
        "b16", 8, 'B', 'A'
        "b17", 8, 'B', 'B'
        "b18", 8, 'B', 'A'
        "b19", 9, 'B', 'B'
        "b20", 9, 'B', 'A'
    ]
    |> List.map (fun (key, successes, original, balanced) ->
        { Key = key; Successes = successes; Trials = 10; Original = original; Balanced = balanced })

let counts =
    let successes = [| for batch in batches -> batch.Successes |]
    let trials = [| for batch in batches -> batch.Trials |]
    Response.Binomial(ReadOnlySpan<int> successes, ReadOnlySpan<int> trials)

let checkSampling (fit: Posterior) =
    let rows = List.ofSeq (fit.Summary())
    let energy = [ for chain in 0 .. fit.Chains - 1 -> fit.Ebfmi chain ]

    // An undefined diagnostic is NaN and fails its comparison.
    let reliable (row: ElementSummary) =
        row.RankNormalizedRHat <= 1.01 && row.BulkEffectiveSampleSize >= 400. && row.TailEffectiveSampleSize >= 400.

    {
        Divergences = fit.Divergences
        DepthHits = fit.MaximumDepthHits
        RHat = rows |> List.map _.RankNormalizedRHat |> List.max
        BulkEss = rows |> List.map _.BulkEffectiveSampleSize |> List.min
        TailEss = rows |> List.map _.TailEffectiveSampleSize |> List.min
        Ebfmi = List.min energy
        Passed =
            fit.Divergences = 0
            && fit.MaximumDepthHits = 0
            && List.forall (fun value -> value >= 0.3) energy
            && List.forall reliable rows
    }

let printCheck attempt source check =
    match check with
    | Some c -> printfn "%-7d %-9s %7.4f %7.4f %7.4f %9.4f" attempt source c.Spread c.GapAtLeast c.GapAtMost c.MeanGap
    | None -> printfn "%-7d %-9s %7s %7s %7s %9s" attempt source "-" "-" "-" "-"

let describe estimate =
    match estimate with
    | StructuralZero -> "0 by construction"
    | Sampled(mean, lower, upper) -> sprintf "%.4f, 90%% interval %.4f to %.4f" mean lower upper
    | Unavailable reason -> $"unavailable because {reason}"

let numbers (rows: Attempt list) = rows |> List.map (fun row -> string row.Plan.Number) |> String.concat ", "

// A failed fit or an unreliable score has no rank.
let reliableScore (attempt: Attempt) = attempt.Score |> Option.filter (fun score -> score.WarningCount = 0)

let printChange name candidate reference =
    match reliableScore candidate, reliableScore reference with
    | Some first, Some second ->
        let change = ModelComparison.Compare(reference = second, candidate = first)
        printfn "ELPD %s: %.4f, paired standard error %.4f" name change.ElpdDifference change.StandardError
        Some change
    | _ ->
        printfn "ELPD %s: unavailable" name
        None

let report (label: Batch -> char) (rows: Attempt list) =
    printfn ""
    printfn "%-7s %-8s %4s %-26s %-7s priors" "attempt" "model" "seed" "purpose" "average"

    for row in rows do
        let plan = row.Plan
        let average = if plan.Average then "yes" else "no"
        printfn "%-7d %-8s %4d %-26s %-7s %s" plan.Number plan.Model row.Seed plan.Purpose average plan.Priors

    printfn ""
    printfn "Share of simulated datasets at least as spread out, with at least the gap and with at most the gap"
    printfn "%-7s %-9s %7s %7s %7s %9s" "attempt" "from" "spread" "gap >=" "gap <=" "mean gap"

    for row in rows do
        printCheck row.Plan.Number "prior" (Some row.Prior)
        printCheck row.Plan.Number "posterior" row.Posterior

    printfn ""
    printfn "%-7s %9s %6s %7s %9s %9s %7s sampling" "attempt" "divergent" "depth" "R-hat" "bulk ESS" "tail ESS" "E-BFMI"

    for row in rows do
        let s = row.Sampling
        printfn
            "%-7d %9d %6d %7.4f %9.0f %9.0f %7.2f %s"
            row.Plan.Number
            s.Divergences
            s.DepthHits
            s.RHat
            s.BulkEss
            s.TailEss
            s.Ebfmi
            (if s.Passed then "passed" else "failed")

    printfn ""
    printfn "%-7s %9s %15s expected difference, B minus A" "attempt" "ELPD" "Pareto warnings"

    for row in rows do
        let difference = describe row.Difference
        match row.Score with
        | Some score -> printfn "%-7d %9.4f %15d %s" row.Plan.Number score.Elpd score.WarningCount difference
        | None -> printfn "%-7d %9s %15s %s" row.Plan.Number "-" "-" difference

    // An average also needs the choice made before fitting.
    let ranked, omitted = rows |> List.partition (fun row -> (reliableScore row).IsSome)
    let order = ranked |> List.sortByDescending (fun row -> row.Score.Value.Elpd)
    printfn ""
    printfn "Ranking by ELPD: %s" (numbers order)
    printfn "Left out of the ranking: %s" (numbers omitted)
    printfn "Eligible for averaging: %s" (ranked |> List.filter _.Plan.Average |> numbers)

    // Positive changes favor the first model of each pair.
    printfn ""
    printChange "varying minus common" rows[1] rows[0] |> ignore

    match printChange "separate minus varying" rows[3] rows[1] with
    | Some change ->
        printfn "%-5s %-7s %9s %6s %8s" "batch" "process" "successes" "trials" "change"
        for batch, value in Seq.zip batches change.PointwiseDifferences do
            printfn "%-5s %-7c %9d %6d %8.4f" batch.Key (label batch) batch.Successes batch.Trials value
    | None -> ()

// Each set of labels is a separate experiment. Never add its scores to those of the other one.
let run name (label: Batch -> char) seed =
    let groups = [| for batch in batches -> if label batch = 'A' then 0 else 1 |]

    // The labels stay outside the models, so the same check applies to a model that ignores them.
    let statistics (successes: int -> float) =
        let mutable sum = 0.
        let mutable squares = 0.
        let mutable gap = 0.
        for i in 0 .. groups.Length - 1 do
            let value = successes i
            sum <- sum + value
            squares <- squares + value * value
            gap <- gap + (if groups[i] = 1 then value else -value)

        // The spread is a multiple of the variance. It stays a whole number, so a simulation can tie with the data.
        // Each process has ten batches.
        struct (float groups.Length * squares - sum * sum, abs gap / 10.)

    let struct (observedSpread, observedGap) =
        let successes = [| for batch in batches -> float batch.Successes |]
        statistics (fun i -> successes[i])

    // Compare whole simulated datasets with the data. Counts tie often, so work out each tail separately.
    let checkCounts (draws: Predictions) =
        let at (draw: JointDraw) = statistics (fun i -> draw["successes", i])
        let spread draw =
            let struct (value, _) = at draw
            value
        let gap draw =
            let struct (_, value) = at draw
            value
        let weighted i weight = weight * gap (draws.GetDraw(i / draws.Draws, i % draws.Draws))
        {
            Spread = draws.Probability(fun draw -> spread draw >= observedSpread)
            GapAtLeast = draws.Probability(fun draw -> gap draw >= observedGap)
            GapAtMost = draws.Probability(fun draw -> gap draw <= observedGap)
            MeanGap = draws.Weights() |> Array.mapi weighted |> Array.sum
        }

    // Fit every model to a fresh graph.
    let common () =
        bayes {
            let! rate = parameter "rate" (Beta(2., 2.))
            do! observeSuccesses "successes" (Binomial rate) counts
        }
        |> build

    let varying () =
        bayes {
            let! mean = parameter "mean" (Beta(2., 2.))
            let! size = parameter "size" (LogNormal(1., 1.))
            do! observeSuccesses "successes" (BetaBinomial.FromMeanAndConcentration(mean, size)) counts
        }
        |> build

    let separate () =
        bayes {
            let! a = parameter "a" (Beta(2., 2.))
            let! b = parameter "b" (Beta(2., 2.))
            let! _ = deterministic "difference" (10. * (b - a))
            let rate = Functions.Gather(Functions.Concat(a, b), ReadOnlySpan<int> groups)
            do! observeSuccesses "successes" (Binomial rate) counts
        }
        |> build

    let examine plan (create: unit -> Model) (options: NutsOptions) =
        // The library separates the random streams of the prior, the fit and the simulations. Only the two simulations
        // need different seeds.
        let model = create().Compile()
        let prior = model.SamplePrior(simulations, options.Seed)
        let before = checkCounts (model.Simulate(prior, options.Seed))
        let fit = model.Sample options
        let sampling = checkSampling fit
        let failed =
            {
                Plan = plan
                Seed = options.Seed
                Prior = before
                Posterior = None
                Sampling = sampling
                Difference = Unavailable "the sampling checks failed"
                Score = None
            }

        if not sampling.Passed then
            failed
        else
            // A model that has no labels cannot expect any difference. That zero is an assumption and not an estimate.
            let difference =
                if plan.Model = "separate" then
                    let row = fit["difference"].Summary()
                    Sampled(row.Mean, row.Lower, row.Upper)
                else
                    StructuralZero
            { failed with
                Posterior = Some(checkCounts (model.Simulate(fit, options.Seed + 1UL)))
                Difference = difference
                Score = Some(model.LogLikelihood(fit, "successes").Loo())
            }

    let deviation = sqrt (observedSpread / float (batches.Length * (batches.Length - 1)))
    printfn "Labels: %s" name
    printfn "Observed: standard deviation %.4f, absolute gap between process means %.4f" deviation observedGap

    // Decide before fitting which models could enter an average. The simple baseline is here only for comparison.
    let settings offset = NutsOptions(seed + offset, Chains = 4, Warmup = 500, Draws = 2000)
    let rate = "Beta(2, 2) rate"
    let plan number model purpose priors average =
        { Number = number; Model = model; Purpose = purpose; Priors = priors; Average = average }

    [
        examine (plan 1 "common" "simplest baseline" rate false) common (settings 0UL)
        examine
            (plan 2 "varying" "let any batch differ" "Beta(2, 2) mean, LogNormal(1, 1) size" true)
            varying
            (settings 10UL)
        // One step per path and very few draws. This trial is meant to fail its checks.
        examine
            (plan 3 "separate" "quick trial" $"{rate} for A and B" true)
            separate
            (NutsOptions(seed + 20UL, Chains = 4, Warmup = 20, Draws = 50, MaxDepth = 1))
        examine (plan 4 "separate" "repeat 3 with longer paths" $"{rate} for A and B" true) separate (settings 30UL)
    ]
    |> report label

run "original" _.Original 100UL
printfn ""
run "balanced" _.Balanced 200UL
