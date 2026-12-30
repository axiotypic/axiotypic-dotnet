// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Runs the F# code in bayesian/Custom-models.md, under "Find the best-fit estimates", and calls FindBestFit from F#.
module Axiotypic.Statistics.Bayesian.FSharp.Tests.BestFitTests

open System
open Xunit
open Axiotypic.Numerics.Optimization
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open type Axiotypic.Statistics.Bayesian.Functions

let private bestFit (model: CompiledModel) (from: float array) tolerance =
    let loss =
        ObjectiveGradient(fun point gradient ->
            let logLikelihood = model.Evaluate(point, gradient)

            for i in 0 .. gradient.Length - 1 do
                gradient[i] <- -gradient[i]

            -logLikelihood)

    Lbfgs.Minimize(loss, ReadOnlySpan<float>(from), LbfgsOptions(GradientTolerance = tolerance))

[<Fact>]
let ``Every start and tolerance gives the same estimates`` () =
    let days = [| 0.; 1.; 3.; 7.; 14. |]
    let recalled = [| 51; 44; 35; 22; 12 |] // Out of 60 people on each day.

    let model =
        bayes {
            let! u = freeParameterOn "u" (Dimension("coordinate", 2))
            let start = Logistic u[0] // Between 0 and 1.
            let rate = Exp u[1] // Greater than 0.
            let share = start * Exp(-rate * days)
            do! observeSuccesses "recalled" (Binomial share) (Response.Binomial(recalled, 60))
        }
        |> build

    let compiled = model.Compile()

    // The C# tests compare these with a reference at 40 digits.
    for from in [ [| 0.; -2. |]; [| -2.; 1. |]; [| 2.; -4. |] ] do
        for tolerance in [ 1e-6; 1e-9 ] do
            let fit = bestFit compiled from tolerance
            let best = fit.Point.ToArray()
            Assert.True fit.Converged
            Assert.Equal(0.834178, 1. / (1. + exp -best[0]), 1e-6)
            Assert.Equal(0.110446, exp best[1], 1e-6)
            Assert.Equal(-10.919447, -fit.Value, 1e-6)

[<Fact>]
let ``A smaller tolerance moves an estimate without a limit`` () =
    let certain =
        bayes {
            let! logOdds = freeParameter "logOdds"
            do! observeSuccesses "hits" (Binomial(Logistic logOdds)) (Response.Binomial([| 20 |], 20))
        }
        |> build

    let compiled = certain.Compile()

    for tolerance in [ 1e-6; 1e-9 ] do
        let fit = bestFit compiled [| 0. |] tolerance
        Assert.True fit.Converged
        Assert.InRange(fit.Point.Span[0], log (20. / tolerance), log (20. / tolerance) + 1.)

[<Fact>]
let ``Starts can agree on the fit but not on the estimates`` () =
    let groups =
        bayes {
            let! v = freeParameterOn "v" (Dimension("coordinate", 5))
            let effects = Exp v[1] * v[[| 2; 3; 4 |]] // The spread times one number for each group.
            do! observeSuccesses "hits" (Binomial(Logistic(v[0] + effects))) (Response.Binomial([| 12; 17; 6 |], 20))
        }
        |> build

    let compiled = groups.Compile()

    for logSpread, spread in [ -2., 0.19; 0., 1.16; 2., 7.03 ] do
        let fit = bestFit compiled [| 0.; logSpread; 0.; 0.; 0. |] 1e-6
        Assert.True fit.Converged
        Assert.Equal(-4.783974, -fit.Value, 1e-6)
        Assert.Equal(spread, exp fit.Point.Span[1], 0.05 * spread)

let private describe (model: Model) =
    match model.FindBestFit(BestFitOptions 1434UL).Value with
    | :? BestFit as fit ->
        let estimate = fit.Estimates[0]

        match estimate.Position with
        | RangePosition.AtEdge -> $"{estimate.Name} is at {estimate.Value}"
        | _ -> $"{estimate.Name} is {estimate.Value:F2} ± {estimate.StandardError.Value:F2}"
    | :? FlatLikelihood -> "flat"
    | :? SeveralBestFits as several -> $"{several.Fits.Count} fits"
    | :? SearchStopped -> "stopped"
    | _ -> "empty"

[<Fact>]
let ``FindBestFit gives each case of the result`` () =
    let hits (count: int) =
        bayes {
            let! p = parameter "p" (Beta(1., 1.))
            do! observeSuccesses "hits" (Binomial p) (Response.Binomial([| count |], 20))
        }
        |> build

    // By hand, the standard error is the root of 0.6 × 0.4 / 20.
    Assert.Equal("p is 0.60 ± 0.11", describe (hits 12))
    Assert.Equal("p is at 1", describe (hits 20))

    let twoMeans =
        bayes {
            let! a = parameter "a" (Normal(0., 1.))
            let! b = parameter "b" (Normal(0., 1.))
            do! observeValues "y" (normal (a + b) 1.) [| 1.; 2. |]
        }
        |> build

    Assert.Equal("flat", describe twoMeans)

    // Only the size of x matters, not its sign.
    let sign =
        bayes {
            let! x = parameter "x" (Normal(0., 3.))
            do! observeValues "y" (normal (x * x) 1.) [| 3.; 5. |]
        }
        |> build

    Assert.Equal("2 fits", describe sign)

    // Every value is the same, so the density has no limit as sd goes to zero.
    let same =
        bayes {
            let! mean = parameter "mean" (Normal(0., 10.))
            let! sd = parameter "sd" (HalfNormal 1.)
            do! observeValues "y" (normal mean sd) [| 5.; 5.; 5. |]
        }
        |> build

    Assert.Equal("stopped", describe same)
