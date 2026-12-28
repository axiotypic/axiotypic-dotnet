#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// Can a model predict the spread of batch counts and still miss the difference between processes?
open System
open System.Globalization
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling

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
    let groups = PredictionGroups(ReadOnlySpan rowKeys, ReadOnlySpan(batches |> Array.map label))
    let target =
        ObservationTarget("y", ReadOnlySpan rowKeys, "successes per batch", $"known process with {assignment} labels")
    let counts = Response.Binomial(ReadOnlySpan<int> successes, ReadOnlySpan<int> trials)

    let observedGap =
        batches |> Array.sumBy (fun row -> if label row = "B" then row.Successes else -row.Successes) |> abs
    let keys = batches |> Array.filter (fun row -> label row = "A") |> Array.map _.Key
    printfn ""
    printfn "%s | observed gap %.1f | A batches %s" assignment (float observedGap / 10.) (String.concat " " keys)
    printfn
        "Model | Purpose | Priors | Seed | Prior spread gap-high gap-low | Divergences Depth E-BFMI R-hat Bulk Tail | Posterior spread gap-high gap-low | Expected B-A | LOO ELPD | Warnings"

    // Integer multiples of variance and gap keep ties exact.
    let spread =
        DataStatistic(fun values ->
            let mutable sum, squares = 0., 0.
            for x in values do
                sum <- sum + x
                squares <- squares + x * x
            float values.Length * squares - sum * sum)
    let total =
        DataStatistic(fun values ->
            let mutable result = 0.
            for x in values do
                result <- result + x
            result)
    let check (spread: PredictiveStatistic) (totals: GroupedStatistics) =
        // Equal group sizes let us compare totals within each draw.
        let gap = totals.Contrast("B", "A", fun b a -> abs (b - a))
        sprintf "%.5f %.5f %.5f" spread.AtLeastObserved gap.AtLeastObserved gap.AtMostObserved

    let separatePrior () =
        let model = Model()
        let a = model.Parameter("a", Beta(2., 2.))
        let b = model.Parameter("b", Beta(2., 2.))
        model.Deterministic("difference", 10. * (b - a)) |> ignore
        model, Functions.Concat(a, b)

    let rebuild (split: RefitSplit) =
        let model, rates = separatePrior ()
        let law (labels: int array) = Binomial(Functions.Gather(rates, ReadOnlySpan<int> labels))
        split.Prepare(model, law (split.Training group), law (split.HeldOut group))

    let showInfluence (fit: Posterior) (score: PredictiveScore) =
        // Batches 09 and 11 each have five successes. Delete one batch per fit, keeping both processes.
        let quantity = InfluenceTarget(target, "difference", "expected B-A per ten trials", groups)
        let options = NutsOptions(7150UL, Chains = 4, Warmup = 500, Draws = 2000, TargetAcceptance = 0.8)
        let report = score.Influence(fit, quantity, ReadOnlySpan [| "09"; "11" |], options, rebuild, workers = 2)
        printfn "Influence | %s | seed | status | original k | warning | full | omitted | change" quantity.Scale
        for row in report.Rows do
            let attempt = row.Attempt
            let original = attempt.Original
            let result =
                match row.Omitted with
                | null -> "unavailable | unavailable"
                | estimate -> sprintf "%.5f | %.5f" estimate.Mean row.Change.Value
            printfn
                "Omit %s | %s | %d | %O | %.4f | %O | %.5f | %s"
                row.RowKey
                (label batches[original.Unit])
                attempt.Options.Seed
                attempt.Status
                original.ParetoK.Value
                original.HasWarning
                report.Full.Mean
                result

    let examine name purpose priors seed maxDepth (builder: Model) =
        builder.IdentifyObservations target
        let model = builder.Compile()
        let draws = model.SamplePrior(8000, seed)
        let statistics = model.CheckStatistics(draws, "y", seed + 1UL, spread, groups, total)
        let prior = check statistics.Pooled statistics.Grouped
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

        if not (fit.CheckSampling().Passed) then
            printfn "unavailable | unavailable | unavailable | failed sampling check"
            None
        else
            // The posterior interval and PIT below need the replicated counts.
            let predictions = model.CheckPredictions(fit, "y", seed + 3UL, groups)
            let posterior = check (predictions.Statistic spread) (predictions.ByGroup total)
            let expected =
                if name = "separate" then sprintf "%.5f" (fit["difference"].Summary().Mean) else "0 structural"
            let score = model.LogLikelihood(fit, "y").Loo()
            printfn "%s | %s | %.5f | %d" posterior expected score.Elpd score.WarningCount
            if name = "common" then
                // A precise mean for p can coexist with poor predictions of both spread and gap.
                let rate = fit["p"].Summary()
                let precision = if rate.MeetsMeanTolerance 0.002 then "met" else "unmet"
                printfn
                    "Common rate | sampling passed | mean MCSE %.6f | tolerance 0.002 %s"
                    rate.MonteCarloStandardError
                    precision
            let first = predictions.Intervals()[0]
            let pit = predictions.Pit(seed + 4UL)
            printfn
                "Batch %s | %s | observed %.0f | 90%% interval [%.0f, %.0f] | PIT %.5f"
                batches[0].Key
                name
                predictions.Observed[0]
                first.Lower
                first.Upper
                pit[0]
            if name = "separate" && purpose = "candidate" then showInfluence fit score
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
        let model, rates = separatePrior ()
        model.Observe("y", Binomial(Functions.Gather(rates, ReadOnlySpan<int> group)), counts)
        model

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
printfn "Each batch has ten trials. Shares include ties for spread (upper tail) and gap (upper and lower tails)."
printfn "Seeds use offsets 0, 1, 2 and 3 for prior draws, prior predictions, fitting and posterior predictions."
printfn "Offset 4 randomizes the posterior PIT within tied counts. Each interval covers one batch at a time."
printfn "4 chains, 500 warm-up steps, 2000 draws per chain, target acceptance 0.8."
printfn "R-hat is the maximum. E-BFMI and effective sample sizes are minima."
printfn "Expected B-A is signed. The observed gap is absolute. Structural means zero by construction."
printfn "ELPD changes are candidate minus reference with paired standard errors."
run "original" _.Original
run "balanced" _.Balanced
