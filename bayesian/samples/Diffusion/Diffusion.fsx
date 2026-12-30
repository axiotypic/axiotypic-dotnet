#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// How fast does evidence build up, and how much of it does a person want before choosing?
open System
open Axiotypic.Content
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Distributions
open type Axiotypic.Statistics.Bayesian.Functions

// Both series have this form after division by their largest exponential. The sum starts at 1, so it cannot round to
// zero while the rate is large: 1 - 3 exp(-rate) + 5 exp(-3 rate) - 7 exp(-6 rate) + ...
let logSeries terms (rate: Expr) =
    let mutable sum = Expr.FromDouble 1.
    for k in 1 .. terms - 1 do
        let factor = if k % 2 = 0 then 2 * k + 1 else -(2 * k + 1)
        sum <- sum + float factor * Exp(-0.5 * float k * float (k + 1) * rate)
    Log sum

// The next two return the same value for every ratio u. They give the log density of the time to one boundary, without
// drift and with the boundaries one unit apart. For u up to 0.5 the first term left out here is below 1e-16 of the sum.
let logShort terms (u: Expr) = -0.5 * log (8. * Math.PI) - 1.5 * Log u - 0.125 / u + logSeries terms (1. / u)
let logLong (u: Expr) = log Math.PI - 0.5 * Math.PI * Math.PI * u + logSeries 6 (4. * Math.PI * Math.PI * u)

// Use each series only where it needs few terms. The ratio is the decision time over the squared boundary distance.
let bothSeries (ratio: Expr) =
    let switch = Expr.FromDouble 0.5
    logShort 6 (Min(ratio, switch)) + logLong (Max(ratio, switch)) - logShort 6 switch

// Do not copy this one. It uses the series for short times everywhere, which gives false answers.
let shortSeriesOnly (ratio: Expr) = logShort 11 ratio

// The time that a path takes to move a distance forward for the first time. Its distribution is inverse Gaussian.
// This form of the method of Michael, Schucany and Haas also works at a speed of zero, where the mean is infinite.
let firstPassage distance speed rng =
    let z = NormalDistribution.Standard.Sample rng
    let square = z * z
    let sum = square + 2. * distance * speed
    let time = 2. * distance * distance / (sum + sqrt (square * (square + 4. * distance * speed)))
    let other = distance / speed
    if rng.NextDouble() * (distance + speed * time) < distance then time else other * other / time

// A path that reaches the boundary ahead at this time may have touched the other one on the way. The chance that it
// did not is the product of (1 - exp(-n / ratio)) cubed over n = 1, 2, ... It equals the sum in logSeries.
let avoidsOtherBoundary ratio (rng: IRandomSource) =
    let limit = rng.NextDouble()
    let step = exp (-1. / ratio)
    let rec survives chance power =
        if power > 1e-17 then
            let next = chance * ((1. - power) * (1. - power) * (1. - power))
            next > limit && survives next (power * step)
        else
            true
    survives 1. step

// Draw one trial from its drift, boundary distance and delay, without stepping through time.
let draw drift boundary delay (rng: IRandomSource) =
    // From a start midway, the decision time has the same distribution at both boundaries. Draw the choice by itself.
    let choice = if rng.NextDouble() * (1. + exp (-drift * boundary)) < 1. then 1. else -1.

    // Propose the time to the boundary ahead as if there were no other. At least half of these are kept.
    let rec decide () =
        let time = firstPassage (boundary / 2.) (abs drift) rng
        if avoidsOtherBoundary (time / (boundary * boundary)) rng then time else decide ()
    choice * (delay + decide ())

// One trial: the response time in seconds, negative if the evidence reached the lower boundary.
let trial (logPassage: Expr -> Expr) (drift: Expr) (boundary: Expr) (delay: Expr) =
    CustomDistribution(
        "Diffusion",
        DistributionSupport.Real,
        [| drift; boundary; delay |],
        (fun trial p ->
            let v, a = p[0], p[1]
            let response = Max(trial, -trial)
            let choice = trial / response
            let decision = response - p[2]
            0.5 * v * (choice * a - v * decision) - 2. * Log a + logPassage (decision / (a * a))),
        draw = (fun p rng -> draw p[0] p[1] p[2] rng)
    )

let build logPassage (trials: float array) =
    bayes {
        let! drift = parameter "drift" (normal 0. 2.)
        let! boundary = parameter "boundary" (HalfNormal 2.)

        // Every response takes longer than the delay, so no value above the fastest response is possible.
        let! delay = parameter "delay" (Uniform(0., trials |> Array.map abs |> Array.min))
        do! observeValues "trials" (trial logPassage drift boundary delay) trials
    }
    |> build

// The smallest response time that at least this share of the trials do not exceed.
let responseTime share (trials: float array) =
    let times = trials |> Array.map abs |> Array.sort
    times[int (ceil (share * float times.Length)) - 1]

do
    // Simulate 200 trials, so that we know the answer. The delay and the response times are in seconds.
    let random = Philox 1433UL
    let trials = Array.init 200 (fun _ -> draw 1. 1.3 0.3 random)

    // Fit the density that works at every time, then the one that fails when the boundary distance is small. Start two
    // chains near the false answer of the second density. A start holds the sampler's coordinates: the drift, the
    // logarithm of the boundary distance and, at 0, a delay of half the fastest response.
    let starts = [| 0.03; 0.03; 1.; 1. |]
    let positions = starts |> Array.map (fun boundary -> [| 0.; log boundary; 0. |])
    let options = NutsOptions(1434UL, Chains = starts.Length)
    let model = build bothSeries trials
    let fit = model.Sample(options, positions)
    let trap = (build shortSeriesOnly trials).Sample(options, positions)

    use page = new ConsoleContentWriter(Console.Out)
    let chainMean (posterior: Posterior) chain = Array.average (posterior["boundary"].ByChain()[chain])
    page.WriteHeading(1, "Mean boundary distance in each chain")
    page.WriteTable(
        Array.indexed starts,
        ContentColumn("Chain", (fun (chain, _) -> box chain)),
        ContentColumn("Start", (fun (_, start) -> start), Format = "F2"),
        ContentColumn("Both series", (fun (chain, _) -> chainMean fit chain), Format = "F3"),
        ContentColumn("11 terms", (fun (chain, _) -> chainMean trap chain), Format = "F3")
    )

    page.WriteHeading(1, "Sampling check with 11 terms")
    page.WriteLineFormat $"Divergences: {trap.Divergences}"
    page.Write(trap.CheckSampling())

    page.WriteHeading(1, "Sampling check with both series")
    page.WriteLineFormat $"Divergences: {fit.Divergences}"
    page.Write(fit.CheckSampling())

    page.WriteHeading(1, "Estimates with both series")
    page.WriteTable(
        [ "drift", 1.; "boundary", 1.3; "delay", 0.3 ]
        |> List.map (fun (name, truth) -> {| Name = name; Truth = truth; Summary = fit[name].Summary() |}),
        ContentColumn("Parameter", _.Name),
        ContentColumn("Truth", _.Truth, Format = "F2"),
        ContentColumn("Mean", _.Summary.Mean, Format = "F3"),
        ContentColumn("SD", _.Summary.StandardDeviation, Format = "F3"),
        ContentColumn("5%", _.Summary.Lower, Format = "F3"),
        ContentColumn("95%", _.Summary.Upper, Format = "F3")
    )

    // Simulate 200 new trials from each posterior draw. Does the model reproduce what the observed trials look like?
    let check = model.CheckPredictions(fit, "trials", seed = 1435UL)
    let share =
        check.Statistic(fun values -> values.ToArray() |> Array.averageBy (fun trial -> if trial > 0. then 1. else 0.))
    let median = check.Statistic(fun values -> values.ToArray() |> responseTime 0.5)
    let slow = check.Statistic(fun values -> values.ToArray() |> responseTime 0.9)
    page.WriteHeading(1, "Simulated trials from the fit")
    page.WriteTable(
        [ "Share of upper choices", share; "Median response time", median; "90% response time", slow ]
        |> List.map (fun (name, statistic) ->
            {| Name = name; Observed = statistic.Observed; Simulated = statistic.Replicated.Summary() |}),
        ContentColumn("Statistic", _.Name),
        ContentColumn("Observed", _.Observed, Format = "F3"),
        ContentColumn("Mean", _.Simulated.Mean, Format = "F3"),
        ContentColumn("5%", _.Simulated.Lower, Format = "F3"),
        ContentColumn("95%", _.Simulated.Upper, Format = "F3")
    )
