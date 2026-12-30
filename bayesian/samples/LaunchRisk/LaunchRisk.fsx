#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"
#load "BuildLaunchRisk.fs"
#I "../bin"
#r "LaunchRisk.dll"

// How much does a conclusion about shuttle launches in the cold depend on the link, on one flight and on the prior?
//
// The program answers with the sampler, and checks the sampler in two other ways that work because there are only two
// parameters: a sum on a grid, and weighted draws from a t distribution. The C# files beside this script hold those two.

open System
open System.IO
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Bayesian.Samples.Launches
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions

let flights = LaunchModel.Read(Path.Combine(__SOURCE_DIRECTORY__, "Flights.csv"))

// The chance of trouble on some flights. The line has a height at 65 °F and a slope per 10 °F.
let chance (link: LinkCurve) (rows: Flight array) (line: Expr) =
    let design = LaunchModel.Rows(rows |> Array.map _.Temperature)
    link.Chance.Invoke(Dot(design.AsTensorSpan(), line))

// Every model reports the slope in the usual unit and the chance of trouble at the temperature of every flight.
let report link (line: Expr) =
    bayes {
        let! _ = deterministic "slope" (line[1] / 10.)
        let! _ = deterministic "chance" (chance link flights line)
        return ()
    }

// The same two priors hold for every link: trouble is likely at 55 °F and unlikely at 75 °F.
let line (link: LinkCurve) =
    bayes {
        let! line = coefficientsFromProbabilities "line" (link.Prior.Invoke LaunchModel.Chances)
        do! report link line.Values
        return line.Values
    }

let launches link =
    let struct (model, _) =
        buildWith (
            bayes {
                let! line = line link
                let law = binomial (chance link flights line)
                let! _ = deterministic "logChance" (law.LogProbabilities(LaunchModel.Trouble flights))
                do! observeSuccesses "trouble" law (LaunchModel.Trouble flights)
            }
        )
    model.IdentifyObservations(LaunchModel.Target flights)
    model.Compile()

// Leave out some flights and keep the prior. The average log chance of those flights over the fits with and without them
// gives both divergences.
let rebuild link (split: RefitSplit) =
    let omitted = split.HeldOut flights
    let struct (model, line) =
        buildWith (
            bayes {
                let! line = line link
                let law = binomial (chance link omitted line)
                let! _ = deterministic "omittedLogChance" (law.LogProbabilities(LaunchModel.Trouble omitted))
                return line
            }
        )
    split.Prepare(model, binomial (chance link (split.Training flights) line), binomial (chance link omitted line))

// Keep the prior for the chance at 55 or 75 °F, or neither. Without it, every height of the line there is equally likely.
let partial (link: LinkCurve) keep55 keep75 =
    let constant = DesignMatrixBuilder().Continuous<float>("constant", [| 1. |]).Build()
    let height name profile keep =
        bayes {
            if keep then
                let chances = [| LaunchModel.Chances.Probabilities[profile] |]
                let prior = link.Prior.Invoke(ProfileProbabilityPrior.Create(constant, ReadOnlySpan chances))
                let! beta = coefficientsFromProbabilities name prior
                return beta.Values[0]
            else
                return! freeParameter name
        }
    let struct (model, _) =
        buildWith (
            bayes {
                let! low = height "height55" 0 keep55
                let! high = height "height75" 1 keep75
                let line = Concat [| (low + high) / 2.; (high - low) / 2. |]
                do! report link line
                do! observeSuccesses "trouble" (binomial (chance link flights line)) (LaunchModel.Trouble flights)
            }
        )
    model.IdentifyObservations(LaunchModel.Target flights)
    model.Compile()

do
    use page = new ConsoleContentWriter(Console.Out)

    // A flat prior spreads its belief over every line, so no share of it is left for any one. It has no evidence.
    try
        (partial LinkCurve.Logit false false).EstimateEvidence(1000, 1UL, "identity") |> ignore
    with :? InvalidOperationException as refusal ->
        page.WriteLineFormat $"Refused: {refusal.Message}"

    // Fit each link with the sampler, with weighted draws and with a grid.
    let options = NutsOptions(1067UL, Chains = 4, Warmup = 1000, Draws = 2000, TargetAcceptance = 0.95)
    let withSeed seed draws = NutsOptions(seed, Chains = 4, Warmup = 1000, Draws = draws, TargetAcceptance = 0.95)
    let results =
        [|
            for i, link in Seq.indexed LinkCurve.All do
                let model = launches link
                let proposal = SplitT.Fit(model, Peak.Find(model, ReadOnlySpan [| 0.; 0. |]))
                {|
                    Link = link
                    Model = model
                    Fit = model.Sample(withSeed (options.Seed + uint64 i) options.Draws)
                    Weighted = WeightedDraws.ToPrecision(model, proposal, 0.005, seed = 1 + 2 * i)
                    Grid = FlightIntegral.Create(link, flights)
                    Evidence = model.EstimateEvidence(400_000, 1073UL + uint64 i, "identity")
                |}
        |]

    let passed = results |> Array.forall (fun row -> row.Fit.CheckSampling().Passed && row.Weighted.IsStable)
    page.WriteHeading(1, "Mean slope per °F, three ways")
    page.WriteLineFormat $"Every check passed: {passed}"
    let slope (weighted: WeightedDraws) = weighted.Average(fun line -> line[1] / 10.)
    page.WriteTable(
        results,
        ContentColumn("Link", _.Link.Name),
        ContentColumn("Sampler", (fun row -> row.Fit["slope"].Summary().Mean), Format = "F4"),
        ContentColumn("Sampler error", (fun row -> row.Fit["slope"].Summary().MonteCarloStandardError), Format = "F4"),
        ContentColumn(
            "Weighted draws",
            (fun row ->
                let struct (mean, _) = slope row.Weighted
                mean),
            Format = "F4"
        ),
        ContentColumn(
            "Weighted error",
            (fun row ->
                let struct (_, error) = slope row.Weighted
                error),
            Format = "F4"
        ),
        ContentColumn("Grid", _.Grid.All.Slope, Format = "F4")
    )

    // One million times each evidence, and its standard error.
    let million logEvidence = 1e6 * exp logEvidence
    let millionError logEvidence (relativeError: float) = million logEvidence * relativeError
    page.WriteHeading(1, "Evidence for each link")
    page.WriteTable(
        results,
        ContentColumn("Link", _.Link.Name),
        ContentColumn("Prior draws", (fun row -> million row.Evidence.LogEvidence), Format = "F3"),
        ContentColumn(
            "Prior error",
            (fun row -> millionError row.Evidence.LogEvidence row.Evidence.LogEvidenceStandardError),
            Format = "F3"
        ),
        ContentColumn("Weighted draws", (fun row -> million row.Weighted.LogIntegral), Format = "F3"),
        ContentColumn(
            "Weighted error",
            (fun row -> millionError row.Weighted.LogIntegral row.Weighted.RelativeError),
            Format = "F3"
        ),
        ContentColumn("Grid", (fun row -> million row.Grid.All.LogEvidence), Format = "F3")
    )
    let against = results[2].Evidence.ProbabilityAgainst(results[0].Evidence, 0.5)
    page.WriteLineFormat $"Chance of cloglog against logit, if both start at 0.5: {against:F3}"

    // Leave out each flight in turn, and fit the model again every time. Each refit needs random numbers of its own.
    let logit = results[0]
    let score = logit.Model.LogLikelihood(logit.Fit, "trouble").Loo()
    let target = LaunchModel.Target flights
    let influence =
        score.Influence(
            logit.Fit,
            InfluenceTarget(target, "slope", "log odds per °F"),
            ReadOnlySpan(Array.ofSeq target.RowKeys),
            withSeed 2000UL 1000,
            rebuild LinkCurve.Logit,
            workers = 4
        )
    let rest = Array.init flights.Length (fun i -> logit.Grid.Without i)
    let omissions =
        [|
            for i, flight in Array.indexed flights do
                {|
                    Flight = flight
                    Index = i
                    Row = influence.Rows[i]
                    ChanceFromRest = exp (logit.Grid.All.LogEvidence - rest[i].LogEvidence)
                    Moved = Omission.FromIntegrals(logit.Grid.All, rest[i], i)
                |}
        |]
        |> Seq.sortByDescending _.Moved.AllToRest
        |> Seq.truncate 8
        |> Array.ofSeq
    page.WriteHeading(1, "Leave out one flight")
    page.WriteLineFormat $"Every refit passed its checks: {influence.IsComplete}"
    page.WriteTable(
        omissions,
        ContentColumn("Launch", _.Flight.Launch),
        ContentColumn("°F", _.Flight.Temperature),
        ContentColumn("Trouble", (fun row -> if row.Flight.Trouble = 1 then "yes" else "no")),
        ContentColumn("Chance from the rest", _.ChanceFromRest, Format = "F3"),
        ContentColumn("Change in slope", _.Row.Change, Format = "F3"),
        ContentColumn(
            "Its error",
            (fun row ->
                let omitted = nonNull row.Row.Omitted
                Double.Hypot(influence.Full.MonteCarloStandardError, omitted.MonteCarloStandardError)),
            Format = "F3"
        ),
        ContentColumn("All to rest", _.Moved.AllToRest, Format = "F3"),
        ContentColumn("Rest to all", _.Moved.RestToAll, Format = "F3"),
        ContentColumn("Predictions", _.Moved.PredictedAllToRest, Format = "F3")
    )

    // The sampler gives the same divergences from two fits, so this also works with more parameters than a grid can handle.
    let warmest = omissions[0]
    let refit = rebuild LinkCurve.Logit (score.LeaveOut warmest.Index)
    let moved = Omission.FromFits(logit.Fit, refit, refit.Training.Sample(withSeed 2500UL 2000), warmest.Flight.Trouble)
    let errors = nonNull moved.StandardErrors
    page.WriteHeading(1, $"Launch {warmest.Flight.Launch} from two fits")
    page.WriteTable(
        [
            "All to rest", moved.AllToRest, errors.AllToRest, warmest.Moved.AllToRest
            "Rest to all", moved.RestToAll, errors.RestToAll, warmest.Moved.RestToAll
            "Predictions", moved.PredictedAllToRest, errors.PredictedAllToRest, warmest.Moved.PredictedAllToRest
        ],
        ContentColumn("Divergence", (fun (name, _, _, _) -> name)),
        ContentColumn("Fits", (fun (_, fits, _, _) -> fits), Format = "F3"),
        ContentColumn("Its error", (fun (_, _, error, _) -> error), Format = "F3"),
        ContentColumn("Grid", (fun (_, _, _, grid) -> grid), Format = "F3")
    )

    // Compare the links again without each of those flights. The third ratio is the second over the first.
    let logEvidence find = results |> Array.map (fun row -> (find row.Grid: FlightPosterior).LogEvidence)
    let ratios =
        [
            "None", logEvidence _.All
            for row in omissions do
                $"Launch {row.Flight.Launch}", logEvidence _.Without(row.Index)
        ]
    let ratio over under (_: string, logs: float array) = exp (logs[over] - logs[under])
    page.WriteHeading(1, "Ratios of evidence without one flight")
    page.WriteTable(
        ratios,
        ContentColumn("Left out", (fun (left, _) -> left)),
        ContentColumn("Probit / logit", (fun row -> ratio 1 0 row), Format = "F3"),
        ContentColumn("Cloglog / logit", (fun row -> ratio 2 0 row), Format = "F3"),
        ContentColumn("Cloglog / probit", (fun row -> ratio 2 1 row), Format = "F3")
    )

    // Keep only a part of the prior. Compare the predictions with those of the whole prior. With a flat prior, very steep
    // lines remain possible, so the slope has a long tail and needs more draws.
    page.WriteHeading(1, "Leave out a part of the prior")
    page.WriteTable(
        [
            for i, (name, keep55, keep75) in
                Seq.indexed
                    [
                        "Only the chance at 55 °F", true, false
                        "Only the chance at 75 °F", false, true
                        "Neither, a flat prior", false, false
                    ] do
                {|
                    Name = name
                    Fit = (partial LinkCurve.Logit keep55 keep75).Sample(withSeed (3000UL + uint64 i) 10_000)
                |}
        ],
        ContentColumn("Prior", _.Name),
        ContentColumn("Passed", (fun row -> if row.Fit.CheckSampling().Passed then "yes" else "no")),
        ContentColumn("Slope", (fun row -> row.Fit["slope"].Summary().Mean), Format = "F3"),
        ContentColumn("Its error", (fun row -> row.Fit["slope"].Summary().MonteCarloStandardError), Format = "F3"),
        ContentColumn(
            "Predictions",
            (fun row -> Omission.Predicted(logit.Grid.All.Chances, Omission.MeanChances row.Fit)),
            Format = "F3"
        )
    )

    // Draw whole sets of 23 launches from the prior, and ask how often one is no likelier than the real one.
    let check = logit.Model.CheckPredictions(logit.Model.SamplePrior(2000, 1072UL), "trouble", seed = 1072UL)
    let surprise = check.Statistic(DataStatistic(fun trouble -> logit.Grid.LogEvidence trouble))
    let events = check.Statistic(DataStatistic(fun trouble -> trouble.ToArray() |> Array.sum))
    page.WriteHeading(1, "Would the prior expect data like these?")
    page.WriteTable(
        [
            "No likelier than the real launches", surprise.AtMostObserved
            "7 or fewer launches with trouble", events.AtMostObserved
            "7 or more launches with trouble", events.AtLeastObserved
        ],
        ContentColumn("Simulated launches", (fun (name, _) -> name)),
        ContentColumn("Share", (fun (_, share) -> share), Format = "F3")
    )

    page.WriteHeading(1, "How well does each link predict one launch from the others?")
    let scores = readOnlyDict [ for row in results -> row.Link.Name, row.Model.LogLikelihood(row.Fit, "trouble").Loo() ]
    page.Write(ModelRanking.Create scores)
