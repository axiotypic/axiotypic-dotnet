#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// What does a test score tell us about growth? Compare the average at each age with a score for one more child.
open System
open System.IO
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Content
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.GaussianProcesses

let questions = 60
let random = Random 1
let ages = Array.init 300 (fun _ -> float (random.Next(24, 97)))
let grid = [| 24.; 36.; 48.; 60.; 72.; 84.; 96. |]

let trueShare age = 1. / (1. + exp (3. - 0.065 * (age - 24.) - 0.6 * sin ((age - 24.) / 14.)))

// Each correct answer increases the chance of another. The resulting count is beta-binomial.
let simulateScore share size =
    let mutable correct = 0
    for asked in 0 .. questions - 1 do
        let probability = (share * size + float correct) / (size + float asked)
        if random.NextDouble() < probability then correct <- correct + 1
    correct

let scores = ages |> Array.map (fun age -> simulateScore (trueShare age) 12.)
let logit (share: Expr) = Functions.Log share - Functions.Log(1. - share)

let scoreLaw (logOdds: Expr) (size: Expr) =
    let alpha = Functions.Logistic logOdds * size
    let beta = Functions.Logistic(-logOdds) * size
    BetaBinomial(alpha, beta)

let model =
    bayes {
        // The priors describe the ends of a straight line on the log odds scale. The curve can depart even there.
        let! early = parameter "early" (Beta(2., 10.))
        let! late = parameter "late" (Beta(5., 2.))
        let start = logit early
        let slope = (logit late - start) / 72.
        let line (months: float array) = start + slope * (Expr.Constant(ReadOnlySpan<float> months) - 24.)

        // The longest scale sets the half-width (3.2 times 40). The shortest sets the count (1.75 times 128 / 8).
        let! position = parameter "position" (Beta(3., 3.))
        let length = 8. + 32. * position
        let! amplitude = parameter "amplitude" (HalfNormal 0.5)
        let basis = HilbertSpaceBasis(center = 60., halfWidth = 128., count = 28)
        let! departure = approximateGaussianProcess "departure" ages basis length (amplitude * amplitude)

        // Children of the same age share a curve value. Each still contributes a separate observation.
        let logMean = log 10.
        let! concentration = parameter "concentration" (LogNormal(logMean, 1.))
        let counts = Response.Binomial(ReadOnlySpan<int> scores, questions)
        do! observeSuccesses "score" (scoreLaw (line ages + departure.Values) concentration) counts
        let! _ = deterministic "curve" (line grid + departure.At(ReadOnlySpan<float> grid))
        return ()
    }
    |> build

// The expected score varies as the fitted curve varies. A new score also varies between children at the same age.
let predict (draws: Posterior) =
    let next = draws.BeginUpdate()
    let curve = next.Fitted "curve"
    let size = next.Fitted "concentration"
    let share = Functions.Logistic curve
    let n = float questions
    let variance = n * share * (1. - share) * (n + size) / (1. + size)
    next.Deterministic("variance", variance) |> ignore
    let trials = Array.create curve.Length questions
    next.Outcome("score", scoreLaw curve size, ReadOnlySpan<int> trials)
    next.PredictExpectedResponse draws, next.Simulate(draws, 2UL)

let fit = model.Sample(NutsOptions(1UL, Chains = 4, Warmup = 1000, Draws = 1000, TargetAcceptance = 0.9))
let summaries = fit.Summary()
let highest = summaries |> Seq.map _.RankNormalizedRHat |> Seq.max
let lowest = summaries |> Seq.map _.BulkEffectiveSampleSize |> Seq.min

// Keep only what the predictions need: joint draws of the curve at the seven ages, and of the concentration.
let saved = fit.Keep("curve", "concentration")
let expected, simulated = predict saved

let loaded =
    use file = new MemoryStream()
    saved.Save file
    file.Position <- 0L
    ParameterDraws.Load<Posterior> file

let rows (draws: DrawSet) = List.ofSeq (draws.Summary())
let means, scoresAgain = predict loaded

let same = rows saved = rows loaded && rows expected = rows means && rows simulated = rows scoresAgain

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteLineFormat $"Divergences: {fit.Divergences}"
    page.WriteLineFormat $"Highest R-hat: {highest:F3}"
    page.WriteLineFormat $"Lowest bulk ESS: {lowest:F0}"
    page.Write(fit.CheckSampling())

    for i in 0 .. grid.Length - 1 do
        let mean = expected["score"].Summary i
        let noise = expected["variance"].Summary(i).Mean
        let predictiveSd = sqrt (mean.StandardDeviation * mean.StandardDeviation + noise)
        let truth = float questions * trueShare grid[i]
        page.WriteHeading(1, page.Options.Format $"{grid[i]:F0} months")
        page.WriteLineFormat $"True mean: {truth:F4}"
        page.WriteLineFormat $"Predictive SD: {predictiveSd:F4}"
        page.WriteTable(
            [ "logOdds", saved["curve"].Summary i; "expected", mean; "simulated", simulated["score"].Summary i ],
            ContentColumn("Quantity", fun (quantity, _) -> quantity),
            ContentColumn("Mean", (fun (_, row) -> row.Mean), Format = "F4"),
            ContentColumn("SD", (fun (_, row) -> row.StandardDeviation), Format = "F4"),
            ContentColumn("5%", (fun (_, row) -> row.Lower), Format = "F4"),
            ContentColumn("95%", (fun (_, row) -> row.Upper), Format = "F4")
        )

    page.WriteLineFormat $"Same answers from the saved file: {same}"
