#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// Can a model predict the spread of batch counts and still miss the difference between processes?
open System
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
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

let compareScores
    (page: ContentWriter)
    predictors
    (pair: string)
    (reference: PredictiveScore option)
    (candidate: PredictiveScore option)
    =
    page.WriteHeading(2, RichText.FromString pair)
    match reference, candidate with
    | Some first, Some second ->
        let comparison = ModelComparison.Compare(first, second)
        page.WriteLineFormat $"ELPD change: {comparison.ElpdDifference:F5}"
        page.WriteLineFormat $"Standard error: {comparison.StandardError:F5}"
        if comparison.HasWarnings then page.WriteLine "Inspect the flagged units before interpreting this comparison."
        page.WriteTable(
            comparison.ByUnit<string * int>(predictors),
            ContentColumn("Batch", fun struct (row, _) -> row.RowKeys[0]),
            ContentColumn("Process", fun struct (_, (processName, _)) -> processName),
            ContentColumn("Count", fun struct (_, (_, count)) -> count),
            ContentColumn("Reference ELPD", (fun struct (row, _) -> row.Reference.Elpd), Format = "F5"),
            ContentColumn("Candidate ELPD", (fun struct (row, _) -> row.Candidate.Elpd), Format = "F5"),
            ContentColumn("Change", (fun struct (row, _) -> row.ElpdDifference), Format = "F5"),
            ContentColumn("Reference k", (fun struct (row, _) -> row.Reference.ParetoK), Format = "F4"),
            ContentColumn("Candidate k", (fun struct (row, _) -> row.Candidate.ParetoK), Format = "F4")
        )
    | _ -> page.WriteLine "Comparison unavailable."

let run (page: ContentWriter) assignment label =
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
    page.WriteHeading(1, RichText.FromString assignment)
    page.WriteLineFormat $"Observed gap: {float observedGap / 10.:F1}"
    page.WriteLine("A batches: " + String.concat " " keys)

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
    let check stage (spread: PredictiveStatistic) (totals: GroupedStatistics) =
        // Equal group sizes let us compare totals within each draw.
        let gap = totals.Contrast("B", "A", fun b a -> abs (b - a))
        {| Stage = stage; Spread = spread.AtLeastObserved; High = gap.AtLeastObserved; Low = gap.AtMostObserved |}

    let writeShares (shares: {| Stage: string; Spread: float; High: float; Low: float |} list) =
        page.WriteTable(
            shares,
            ContentColumn("Stage", _.Stage),
            ContentColumn("Spread", _.Spread, Format = "F5"),
            ContentColumn("Gap high", _.High, Format = "F5"),
            ContentColumn("Gap low", _.Low, Format = "F5")
        )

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
        page.WriteHeading(2, page.Options.Format $"Influence on {quantity.Scale}")
        page.WriteTable(
            report.Rows,
            ContentColumn("Omit", _.RowKey),
            ContentColumn("Process", fun row -> label batches[row.Attempt.Original.Unit]),
            ContentColumn("Seed", fun row -> row.Attempt.Options.Seed),
            ContentColumn("Status", fun row -> row.Attempt.Status),
            ContentColumn("Original k", (fun row -> row.Attempt.Original.ParetoK), Format = "F4"),
            ContentColumn("Warning", fun row -> row.Attempt.Original.HasWarning),
            ContentColumn("Full", (fun _ -> report.Full.Mean), Format = "F5"),
            ContentColumn(
                "Omitted",
                (fun row -> if isNull row.Omitted then null else box row.Omitted.Mean),
                Format = "F5"
            ),
            ContentColumn("Change", _.Change, Format = "F5")
        )

    let examine name purpose priors seed maxDepth (builder: Model) =
        builder.IdentifyObservations target
        let model = builder.Compile()
        let draws = model.SamplePrior(8000, seed)
        let statistics = model.CheckStatistics(draws, "y", seed + 1UL, spread, groups, total)
        let prior = check "Prior" statistics.Pooled statistics.Grouped
        let options =
            NutsOptions(seed + 2UL, Chains = 4, Warmup = 500, Draws = 2000, TargetAcceptance = 0.8, MaxDepth = maxDepth)
        let fit = model.Sample options
        let rows = fit.Summary() |> Seq.toArray
        let energy = [ 0 .. fit.Chains - 1 ] |> List.map fit.Ebfmi |> List.min
        let rHat = rows |> Array.map _.RankNormalizedRHat |> Array.max
        let bulk = rows |> Array.map _.BulkEffectiveSampleSize |> Array.min
        let tail = rows |> Array.map _.TailEffectiveSampleSize |> Array.min
        page.WriteHeading(2, page.Options.Format $"{name} ({purpose})")
        page.WriteLineFormat $"Priors: {priors}"
        page.WriteTable(
            [ fit ],
            ContentColumn("Model", fun _ -> name),
            ContentColumn("Seed", fun _ -> seed),
            ContentColumn("Divergences", _.Divergences),
            ContentColumn("Depth hits", _.MaximumDepthHits),
            ContentColumn("E-BFMI", (fun _ -> energy), Format = "F3"),
            ContentColumn("R-hat", (fun _ -> rHat), Format = "F4"),
            ContentColumn("Bulk ESS", (fun _ -> bulk), Format = "F0"),
            ContentColumn("Tail ESS", (fun _ -> tail), Format = "F0")
        )
        let sampling = fit.CheckSampling()
        page.Write sampling
        if not sampling.Passed then
            writeShares [ prior ]
            page.WriteLine "Posterior predictions and scores are unavailable."
            None
        else
            // The posterior interval and PIT below need the replicated counts.
            let predictions = model.CheckPredictions(fit, "y", seed + 3UL, groups)
            let posterior = check "Posterior" (predictions.Statistic spread) (predictions.ByGroup total)
            writeShares [ prior; posterior ]
            if name = "separate" then
                let difference = fit["difference"].Summary()
                page.WriteLineFormat $"Expected B-A: {difference.Mean:F5}"
            else
                page.WriteLine "Expected B-A: 0 structural"
            let score = model.LogLikelihood(fit, "y").Loo()
            page.WriteLineFormat $"LOO ELPD: {score.Elpd:F5}"
            page.WriteLineFormat $"Warnings: {score.WarningCount}"
            if name = "common" then
                // A precise mean for p can coexist with poor predictions of both spread and gap.
                let rate = fit["p"].Summary()
                let precision = if rate.MeetsMeanTolerance 0.002 then "met" else "unmet"
                page.WriteLineFormat $"Common rate mean MCSE: {rate.MonteCarloStandardError:F6}"
                page.WriteLineFormat $"Tolerance 0.002 {precision}."
            let first = predictions.Intervals()[0]
            let pit = predictions.Pit(seed + 4UL)
            page.WriteLineFormat
                $"Batch {batches[0].Key} observed {predictions.Observed[0]:F0}, 90%% interval [{first.Lower:F0}, {first.Upper:F0}], PIT {pit[0]:F5}."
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
    compareScores page predictors "varying - common" baseline flexible
    compareScores page predictors "separate - varying" flexible separate

    // The baseline helps explain the change. Only the two candidates are considered for averaging.
    let eligible =
        [ "varying", flexible; "separate", separate ]
        |> List.choose (function
            | name, Some score when score.WarningCount = 0 -> Some(name, score.Elpd)
            | _ -> None)
        |> List.sortByDescending snd
        |> List.map fst
    page.WriteLine("Candidates for averaging in ELPD order: " + String.concat " " eligible)

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLine
        "Each batch has ten trials. Shares include ties for spread (upper tail) and gap (upper and lower tails)."
    page.WriteLine
        "Seeds use offsets 0, 1, 2 and 3 for prior draws, prior predictions, fitting and posterior predictions."
    page.WriteLine "Offset 4 randomizes the posterior PIT within tied counts. Each interval covers one batch at a time."
    page.WriteLine "4 chains, 500 warm-up steps, 2000 draws per chain, target acceptance 0.8."
    page.WriteLine "R-hat is the maximum. E-BFMI and effective sample sizes are minima."
    page.WriteLine "Expected B-A is signed. The observed gap is absolute. Structural means zero by construction."
    page.WriteLine "ELPD changes are candidate minus reference with paired standard errors."
    run page "original" _.Original
    run page "balanced" _.Balanced
