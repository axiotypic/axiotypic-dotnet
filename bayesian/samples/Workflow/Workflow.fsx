#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// Can a model predict the spread of batch counts and still miss the difference between processes?
open System
open System.Globalization
open System.IO
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Axiotypic.Modeling

type Batch = { Key: string; Successes: int; Trials: int; Original: string; Balanced: string }

let batches =
    File.ReadAllLines(Path.Combine(__SOURCE_DIRECTORY__, "Batches.csv"))
    |> Array.skip 1
    |> Array.map (fun line ->
        let fields = line.Split ','
        {
            Key = fields[0]
            Successes = int fields[1]
            Trials = int fields[2]
            Original = fields[3]
            Balanced = fields[4]
        })

let compareScores predictors pair (reference: PredictiveScore option) (candidate: PredictiveScore option) =
    match reference, candidate with
    | Some first, Some second ->
        let comparison = ModelComparison.Compare(first, second)
        printfn "%s | %.5f | %.5f" pair comparison.ElpdDifference comparison.StandardError
        if comparison.HasWarnings then printfn "Inspect the flagged units before interpreting this comparison."
        printfn "Batch | Process | Count | Reference ELPD | Candidate ELPD | Change | Reference k | Candidate k"
        for struct (row, (processName, count)) in comparison.ByUnit<string * int>(predictors) do
            printfn
                "%s | %s | %d | %.5f | %.5f | %.5f | %.4f | %.4f"
                row.RowKeys[0]
                processName
                count
                row.Reference.Elpd
                row.Candidate.Elpd
                row.ElpdDifference
                row.Reference.ParetoK.Value
                row.Candidate.ParetoK.Value
    | _ -> printfn "%s | unavailable" pair

let run assignment label =
    let group = batches |> Array.map (fun row -> if label row = "A" then 0 else 1)
    let successes = batches |> Array.map _.Successes
    let trials = batches |> Array.map _.Trials
    let rowKeys = batches |> Array.map _.Key
    let target =
        ObservationTarget("y", ReadOnlySpan rowKeys, "successes per batch", $"known process with {assignment} labels")
    let counts = Response.Binomial(ReadOnlySpan<int> successes, ReadOnlySpan<int> trials)

    // For two groups of ten, integer multiples of the variance and mean gap preserve ties exactly.
    let statistics value =
        let mutable sum, squares, difference = 0., 0., 0.
        for i in 0 .. group.Length - 1 do
            let x = value i
            sum <- sum + x
            squares <- squares + x * x
            difference <- difference + (if group[i] = 1 then x else -x)
        float group.Length * squares - sum * sum, abs difference

    let observedSpread, observedGap = statistics (fun i -> float successes[i])
    let keys = batches |> Array.filter (fun row -> label row = "A") |> Array.map _.Key
    printfn ""
    printfn "%s | observed gap %.1f | A batches %s" assignment (observedGap / 10.) (String.concat " " keys)
    printfn
        "Model | Purpose | Priors | Seed | Prior spread gap | Divergences Depth E-BFMI R-hat Bulk Tail | Posterior spread gap | Expected B-A | LOO ELPD | Warnings"

    let check (draws: Predictions) =
        let spread = draws.Probability(fun d -> fst (statistics (fun i -> d["y", i])) >= observedSpread)
        let gap = draws.Probability(fun d -> snd (statistics (fun i -> d["y", i])) >= observedGap)
        sprintf "%.5f %.5f" spread gap

    let examine name purpose priors seed maxDepth (builder: Model) =
        builder.IdentifyObservations target
        let model = builder.Compile()
        let prior = check (model.Simulate(model.SamplePrior(8000, seed), seed + 1UL))
        let options =
            NutsOptions(seed + 2UL, Chains = 4, Warmup = 500, Draws = 2000, TargetAcceptance = 0.8, MaxDepth = maxDepth)
        let fit = model.Sample options
        let rows = fit.Summary() |> Seq.toArray
        let energy = [ 0 .. fit.Chains - 1 ] |> List.map fit.Ebfmi |> List.min
        let rHat = rows |> Array.map _.RankNormalizedRHat |> Array.max
        let bulk = rows |> Array.map _.BulkEffectiveSampleSize |> Array.min
        let tail = rows |> Array.map _.TailEffectiveSampleSize |> Array.min
        printf
            "%s | %s | %s | %d | %s | %d %d %.3f %.4f %.0f %.0f | "
            name
            purpose
            priors
            seed
            prior
            fit.Divergences
            fit.MaximumDepthHits
            energy
            rHat
            bulk
            tail

        if
            fit.Divergences <> 0
            || fit.MaximumDepthHits <> 0
            || not (energy >= 0.3 && rHat <= 1.01 && bulk >= 400. && tail >= 400.)
        then
            printfn "unavailable | unavailable | unavailable | failed sampling check"
            None
        else
            let posterior = check (model.Simulate(fit, seed + 3UL))
            let expected =
                if name = "separate" then sprintf "%.5f" (fit["difference"].Summary().Mean) else "0 structural"
            let score = model.LogLikelihood(fit, "y").Loo()
            printfn "%s | %s | %.5f | %d" posterior expected score.Elpd score.WarningCount
            Some score

    // Reuse seeds across assignments to isolate the change of labels. Fit fresh models each time.
    let baseline =
        bayes {
            let! p = parameter "p" (Beta(2., 2.))
            do! observeSuccesses "y" (Binomial p) counts
        }
        |> build
        |> examine "common" "baseline" "Beta(2,2)" 10UL 10

    let flexible =
        bayes {
            let! mean = parameter "mean" (Beta(2., 2.))
            let! size = parameter "size" (LogNormal(1., 1.))
            do! observeSuccesses "y" (BetaBinomial.FromMeanAndConcentration(mean, size)) counts
        }
        |> build
        |> examine "varying" "candidate" "Beta(2,2) LogNormal(1,1)" 20UL 10

    let separateModel () =
        bayes {
            let! a = parameter "a" (Beta(2., 2.))
            let! b = parameter "b" (Beta(2., 2.))
            let! _ = deterministic "difference" (10. * (b - a))
            let rates = Functions.Gather(Functions.Concat(a, b), ReadOnlySpan<int> group)
            do! observeSuccesses "y" (Binomial rates) counts
        }
        |> build

    // Deliberately limit the pilot to a single leapfrog step. Keep its failed diagnostic check visible.
    separateModel () |> examine "separate" "pilot" "2 x Beta(2,2)" 40UL 1 |> ignore
    let separate = separateModel () |> examine "separate" "candidate" "2 x Beta(2,2)" 30UL 10

    let predictors = batches |> Array.map (fun row -> row.Key, (label row, row.Successes)) |> readOnlyDict
    compareScores predictors "varying - common" baseline flexible
    compareScores predictors "separate - varying" flexible separate

    // The baseline helps explain the change. Only the two candidates are considered for averaging.
    let eligible =
        [ "varying", flexible; "separate", separate ]
        |> List.choose (function
            | name, Some score when score.WarningCount = 0 -> Some(name, score.Elpd)
            | _ -> None)
        |> List.sortByDescending snd
        |> List.map fst
    printfn "Candidates for averaging in ELPD order | %s" (String.concat " " eligible)

CultureInfo.CurrentCulture <- CultureInfo.InvariantCulture
printfn "Each batch has ten trials. Spread and gap are inclusive upper-tail shares."
printfn "Seeds use offsets 0, 1, 2 and 3 for prior draws, prior predictions, fitting and posterior predictions."
printfn "4 chains, 500 warm-up steps, 2000 draws per chain, target acceptance 0.8."
printfn "R-hat is the maximum. E-BFMI and effective sample sizes are minima."
printfn "Expected B-A is signed. The observed gap is absolute. Structural means zero by construction."
printfn "ELPD changes are candidate minus reference with paired standard errors."
run "original" _.Original
run "balanced" _.Balanced
