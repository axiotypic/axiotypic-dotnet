// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// The same checks as ProbabilityPriors.Tests, which explains the expected values. The project references only
// Axiotypic.Statistics.Bayesian.FSharp.

open System
open System.Globalization
open Axiotypic.DataFrames
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Distributions
open Axiotypic.Statistics.Modeling

// Every exact value is a fraction or the logarithm of one, so this absolute tolerance allows for rounding only.
let tolerance = 1e-12

// The comparison is false for NaN, so NaN fails too.
let near name (expected: float) (actual: float) =
    if not (abs (actual - expected) <= tolerance) then
        let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)
        failwith ("Expected the " + name + " to be " + text expected + ", found " + text actual + ".")

    Console.WriteLine(name + ": " + actual.ToString("F6", CultureInfo.InvariantCulture))

let elicited = BetaElicitation.FromQuantiles(struct (0.25, 0.5), struct (0.5625, 0.75))
near "first shape" 2. elicited.Distribution.Alpha
near "second shape" 1. elicited.Distribution.Beta

let design = DesignMatrixBuilder().Intercept().Continuous<float>("group", [| 0.; 1. |]).Build()
let chances = ProfileProbabilityPrior.Create(design, ReadOnlySpan [| elicited.Distribution; BetaDistribution(3., 3.) |])
let prior = InducedPrior.Logit chances
near "log density of the prior" (log (15. / 128.)) (prior.LogDensity(ReadOnlySpan [| 0.; 0. |]))

let probit = InducedPrior.Probit(chances).LogDensity(ReadOnlySpan [| 0.; 0. |])
near "log density of the probit prior" (log (15. / (16. * Math.PI))) probit
let cloglog = InducedPrior.Cloglog(chances).LogDensity(ReadOnlySpan [| log (log 2.); 0. |])
near "log density of the complementary log-log prior" (log (15. * log 2. ** 2. / 32.)) cloglog

let solved = prior.Solve(ReadOnlySpan [| 0.5; 0.75 |])
near "intercept" 0. solved[0]
near "slope" (log 3.) solved[1]

let counts = Response.Binomial(ReadOnlySpan<int> [| 3; 2 |], ReadOnlySpan<int> [| 4; 2 |])
let spec = RegressionSpec(design, counts, Link.Logit)

let model =
    bayes {
        let! beta = coefficientsFromProbabilities "beta" prior
        do! observe "y" spec beta
    }
    |> build

let gradient = Array.zeroCreate<float> 2
let density = model.Compile().Evaluate(ReadOnlySpan [| 0.; 0. |], Span gradient)
near "log density of the posterior" (log (15. / 2048.)) density
near "derivative for the intercept" 2.5 gradient[0]
near "derivative for the slope" 1. gradient[1]

let binary = Model()
let x = binary.FreeParameter("x")
binary.AddLogDensity(Functions.LogInverseCloglog x)
let miss = 1. - Functions.InverseCloglog x
binary.Observe("miss", Binomial(DistributionInput.FromExpr miss), Response.Binomial(ReadOnlySpan<int> [| 1 |], 1))
let derivative = Array.zeroCreate<float> 1
let value = binary.Compile().Evaluate(ReadOnlySpan [| 4. |], Span derivative)
near "complementary log-log density" (-exp 4.) value
near "complementary log-log derivative" (-exp 4.) derivative[0]

let repeated = DataFrame()
repeated.Add(Series.Create([| 1.; 1. |], name = "group"))

let refused =
    try
        ProfileProbabilityPrior.Create(
            design.Schema.Transform repeated,
            ReadOnlySpan [| BetaDistribution(2., 1.); BetaDistribution(3., 3.) |]
        )
        |> ignore
        false
    with :? ArgumentException as error when error.ParamName = "anchors" ->
        true

if not refused then failwith "A repeated profile was accepted."

Console.WriteLine "A repeated profile was refused."
