#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

// How many fish will an angler land on ten trips, if we have seen that angler before and if we have not?
//
// Anglers of the same age differ. The model gives each one a rate of their own and learns how far the rates vary.

open System
open System.IO
open System.Numerics.Tensors
open Axiotypic.Content
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions

type Angler = { Name: string; Age: float; Trips: int; Fish: int }

let anglers =
    File.ReadAllLines(Path.Combine(__SOURCE_DIRECTORY__, "Catches.csv"))
    |> Array.skip 1
    |> Array.map (fun line ->
        let fields = line.Split ','
        { Name = fields[0]; Age = float fields[1]; Trips = int fields[2]; Fish = int fields[3] })
let fish = anglers |> Array.map _.Fish

// Center age at the mean over anglers, so that the intercept describes an angler of that age.
let meanAge = anglers |> Array.averageBy _.Age

// The sampler starts each coefficient between -2 and 2. Decades keep the squares small enough for such a start.
let columns yearsFromMean =
    let decades = yearsFromMean / 10.
    [| 1.; decades; decades * decades |]

// The rate is fish per trip. LogExposure takes the logarithm of the trips and refuses a row without any.
let rates (rows: Angler array) =
    let age = rows |> Array.map (fun angler -> columns (angler.Age - meanAge))
    let design =
        DesignMatrixBuilder()
            .Intercept()
            .Continuous<float>("decades", age |> Array.map (fun row -> row[1]))
            .Continuous<float>("decadesSquared", age |> Array.map (fun row -> row[2]))
            .Build()
    RegressionSpec(
        design,
        Response.Poisson(ReadOnlySpan<int>(rows |> Array.map _.Fish)),
        Link.Log,
        Offset.LogExposure<int>(ReadOnlySpan<int>(rows |> Array.map _.Trips))
    )

// A variance of 1000 for each coefficient with age in years. A slope per decade is 10 times the slope per year,
// and the coefficient of the square is 100 times as large. The standard deviations grow by the same factors.
let ageCoefficients (spec: RegressionSpec) =
    let schema = spec.Design.Schema
    let priors: (DesignColumn * RealDistribution) array =
        [|
            for column, factor in Seq.zip schema.Columns [ 1.; 10.; 100. ] do
                column, normal 0. (factor * sqrt 1000.)
        |]
    bayes {
        let! beta = coefficientsByColumn "beta" schema priors None
        let! _ = deterministic "betaInYears" (beta.Values * [| 1.; 0.1; 0.01 |])
        return beta
    }

// A normal effect on the log rate of each angler. Both forms describe the same model.
let logNormalRates spec centered =
    let anglers = Dimension("angler", fish.Length)
    bayes {
        let! beta = ageCoefficients spec

        // The precision is one over the variance, so the standard deviation is one over its square root.
        let! precision = parameter "precision" (gamma 0.001 0.001)
        let! sd = deterministic "sd" (Exp(-0.5 * Log precision))
        let! effect =
            if centered then
                parameterOn "effect" anglers (normal 0. sd)
            else
                bayes {
                    let! z = parameterOn "z" anglers (normal 0. 1.)
                    return! deterministic "effect" (sd * z)
                }
        do! observeWithEffects "fish" spec beta effect
    }
    |> build

// A gamma multiplier with mean one on the rate of each angler. The negative binomial has already averaged over it.
let gammaRates (spec: RegressionSpec) =
    bayes {
        let! beta = ageCoefficients spec
        let! precision = parameter "precision" (gamma 0.001 0.001)
        do!
            observeCounts
                "fish"
                (negativeBinomial (spec.PredictMean beta) precision)
                (spec.Response :?> PoissonResponse)
    }
    |> build

// Anglers of the same age share one rate.
let equalRates spec =
    bayes {
        let! beta = ageCoefficients spec
        do! observe "fish" spec beta
    }
    |> build

// The log probability of each count for an angler whose effect is unknown. Average the Poisson probability over the
// normal effect, not the rate. The sum is accurate while the standard deviation times the square root of the count is
// below about 10.
let logProbabilities (logMeans: Expr) (sd: Expr) counts =
    let grid = [| for i in -80 .. 80 -> float i / 10. |]
    let z = Expr.Constant(ReadOnlySpan<float> grid)
    let logDensity = -0.5 * z * z
    let logWeights = logDensity - LogSumExp logDensity
    Concat
        [|
            for i, count in Array.indexed counts do
                let law = poisson (Exp(logMeans[i] + sd * z))
                let same = Response.Poisson(ReadOnlySpan<int>(Array.replicate grid.Length count))
                LogSumExp(logWeights + law.LogProbabilities same)
        |]

do
    use page = new ConsoleContentWriter(Console.Out)

    // An angler who made no trips says nothing about fish per trip, so the model refuses the row.
    try
        rates [| anglers[0]; { anglers[1] with Trips = 0 } |] |> ignore
    with :? ArgumentException as refusal ->
        page.WriteLineFormat $"Refused: {refusal.Message}"

    // Fit the same model in two forms. A higher target acceptance makes the sampler take smaller steps.
    let options = NutsOptions(1074UL, Chains = 4, Warmup = 1000, Draws = 2000, TargetAcceptance = 0.95)
    let spec = rates anglers
    let fit = (logNormalRates spec false).Sample options
    let other = (logNormalRates spec true).Sample options
    page.WriteHeading(1, "One model in two forms")
    page.WriteLineFormat
        $"Every check passed: {fit.CheckSampling().Passed} noncentered, {other.CheckSampling().Passed} centered"
    page.WriteTable(
        [
            "Intercept", "log fish per trip", "betaInYears", 0
            "Age", "per year", "betaInYears", 1
            "Age squared", "per year squared", "betaInYears", 2
            "SD of the effects", "log fish per trip", "sd", 0
        ]
        |> List.map (fun (name, unit, variable, element) ->
            {|
                Name = name
                Unit = unit
                First = fit[variable].Summary element
                Second = other[variable].Summary element
            |}),
        ContentColumn("Quantity", _.Name),
        ContentColumn("Unit", _.Unit),
        ContentColumn("Noncentered mean", (fun row -> row.First.Mean), Format = "F5"),
        ContentColumn("Noncentered SD", (fun row -> row.First.StandardDeviation), Format = "F5"),
        ContentColumn("Centered mean", (fun row -> row.Second.Mean), Format = "F5"),
        ContentColumn("Centered SD", (fun row -> row.Second.StandardDeviation), Format = "F5")
    )

    // Compare one angler from the data with a new angler of the same age. Both plan ten trips.
    let trips = 10
    let seen = anglers |> Array.findIndex (fun angler -> angler.Name = "19")
    let age = columns (anglers[seen].Age - meanAge)

    let next = fit.BeginUpdate()
    next.RetainAll()
    let sd = next.Fitted "sd"
    let typical = Sum(age * next.Fitted "beta")
    let known = typical + (next.Fitted "effect")[seen]

    // Draw one new effect from the population in each draw. All ten trips share it.
    let unseen = typical + next.Parameter("newEffect", normal 0. sd)
    next.Deterministic("known", Exp known) |> ignore
    next.Deterministic("typical", Exp typical) |> ignore
    next.Deterministic("unseen", Exp unseen) |> ignore

    // Averaging exp(effect) over the population gives exp(sd squared / 2).
    next.Deterministic("average", Exp(typical + 0.5 * sd * sd)) |> ignore

    // Score each angler as if new. Average the probability of the count over the effect, not the fitted effect itself.
    let logMeans = spec.LinearPredictor(next.FittedCoefficients "beta")
    next.Deterministic("score", logProbabilities logMeans sd fish) |> ignore

    next.Outcome("knownFish", poisson (Exp(known + log (float trips))), 1)
    next.Outcome("unseenFish", poisson (Exp(unseen + log (float trips))), 1)
    let draws = next.Update(seed = 1075UL)
    let catches = next.Simulate(draws, seed = 1076UL)

    page.WriteHeading(1, page.Options.Format $"Fish per trip at age {anglers[seen].Age}")
    page.WriteTable(
        [
            "Angler 19", draws["known"]
            "One new angler", draws["unseen"]
            "Angler with effect zero", draws["typical"]
            "Average over new anglers", draws["average"]
        ],
        ContentColumn("Rate", (fun (who, _) -> who)),
        ContentColumn("Median", (fun (_, rate) -> rate.Quantile 0.5), Format = "F3"),
        ContentColumn("5%", (fun (_, rate) -> rate.Quantile 0.05), Format = "F3"),
        ContentColumn("95%", (fun (_, rate) -> rate.Quantile 0.95), Format = "F3")
    )

    let integrated (source: Posterior) (scores: VariableDraws) =
        let shape = [| nativeint source.Chains; nativeint source.Draws; nativeint fish.Length |]
        let values = Array.zeroCreate<float>(source.Chains * source.Draws * fish.Length)
        scores.CopyDrawsTo(TensorSpan<float>(values, ReadOnlySpan shape))
        PointwiseLogLikelihood.FromValues(
            source,
            "fish",
            LikelihoodKind.Probability,
            ReadOnlyTensorSpan<float>(values, ReadOnlySpan shape),
            ReadOnlySpan(fish |> Array.map float)
        )

    let simulate (source: Posterior) (law: UpdateModel -> Expr -> CountDistribution) =
        let batch = source.BeginUpdate()
        let logMean = Sum(age * batch.Fitted "beta") + log (float trips)
        batch.Outcome("fish", law batch (Exp logMean), 1)
        batch.Simulate(source, seed = 1076UL)["fish"]

    // Three laws for the differences between anglers: normal effects on the log rate, a gamma multiplier, and none.
    let gammaModel = gammaRates spec
    let gamma = gammaModel.Sample options
    let equalModel = equalRates spec
    let equal = equalModel.Sample options
    page.WriteHeading(1, "Three count mixtures")
    page.WriteLineFormat
        $"Every check passed: {gamma.CheckSampling().Passed} gamma, {equal.CheckSampling().Passed} equal rates"
    page.Write(
        ModelRanking.Create(
            dict
                [
                    "log-normal", (integrated fit draws["score"]).Loo()
                    "gamma", gammaModel.LogLikelihood(gamma, "fish").Loo()
                    "equal rates", equalModel.LogLikelihood(equal, "fish").Loo()
                ]
        )
    )

    page.WriteHeading(1, page.Options.Format $"Fish in {trips} trips at age {anglers[seen].Age}")
    page.WriteTable(
        [
            "Angler 19", catches["knownFish"]
            "New angler, log-normal", catches["unseenFish"]
            "New angler, gamma", simulate gamma (fun batch mean -> negativeBinomial mean (batch.Fitted "precision"))
            "New angler, equal rates", simulate equal (fun _ mean -> poisson mean)
        ],
        ContentColumn("Prediction", (fun (who, _) -> who)),
        ContentColumn("P(none)", (fun (_, count) -> count.Probability(fun fish -> fish = 0.)), Format = "F3"),
        ContentColumn("Median", (fun (_, count) -> count.Quantile 0.5), Format = "F0"),
        ContentColumn("95%", (fun (_, count) -> count.Quantile 0.95), Format = "F0"),
        ContentColumn("P(20 or more)", (fun (_, count) -> count.Probability(fun fish -> fish >= 20.)), Format = "F3")
    )
