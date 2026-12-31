// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Runs the F# code in two guides: bayesian/Curves.md, under "Fit an approximate curve" and "Choose the level and slope that
/// the sampler moves", and bayesian/Priors.md, under "Use an inverse gamma prior for a length scale".
module Axiotypic.Statistics.Bayesian.FSharp.Tests.CurveGuideTests

open Xunit
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.FSharp
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.GaussianProcesses
open Axiotypic.Statistics.Distributions

[<Fact>]
[<Trait("Tier", "Slow")>]
let ``The recovery example gives the basis and the range in the guide`` () =
    let age = [| 0.; 2.; 2.; 4.; 5.; 7.; 9.; 10. |]
    let recovered = Response.Binomial([| 1; 2; 3; 6; 7; 8; 6; 5 |], 10)
    let basis =
        HilbertSpaceBasis.ForLengthScales(
            smallestInput = 0.,
            largestInput = 10.,
            shortestLengthScale = 2.5,
            longestLengthScale = 6.5
        )

    let model =
        build (
            bayes {
                let! level = parameter "level" (Normal(0., 1.5))
                let! length = parameter "length" (InverseGamma(shape = 17., scale = 65.))
                let! sd = parameter "sd" (HalfNormal 1.)
                let! trend = approximateGaussianProcess "trend" age basis length (sd * sd)
                do! observeSuccesses "recovered" (Binomial(Functions.Logistic(level + trend.Values))) recovered
                let! _ = deterministic "grid" (trend.At [| 0.; 2.5; 5.; 7.5; 10. |])
                return ()
            }
        )

    let fit = model.Sample(NutsOptions(17UL), cancellationToken = TestContext.Current.CancellationToken)

    let struct (shortest, longest) = basis.GetLengthScaleRange(smallestInput = 0., largestInput = 10.)
    let outside = fit["length"].Probability(fun value -> value < shortest || value > longest)

    Assert.Equal((5., 18., 15), (basis.Center, basis.HalfWidth, basis.Count))
    Assert.Equal((2.4, 6.5), (shortest, longest))
    // The prior probability is 0.042, and eight ages say little about the length scale.
    Assert.InRange(outside, 0.005, 0.085)

let private month = Array.init 25 (fun i -> float i / 2.)

let private weight =
    [|
        3.4
        4.1
        4.7
        5.3
        5.9
        6.3
        6.8
        6.9
        7.4
        7.6
        7.9
        8.2
        8.4
        8.7
        8.8
        9.2
        9.2
        9.1
        9.4
        9.4
        9.6
        9.8
        9.8
        9.7
        10.
    |]

/// The straight line that fits the curve best at the rows: its value at zero and its slope.
let private lineThrough (x: float array) (curve: Expr) =
    let center = Array.average x
    let spread = x |> Array.sumBy (fun value -> (value - center) ** 2.)
    let weights = x |> Array.map (fun value -> (value - center) / spread)
    let slope = Functions.Sum(curve * weights)
    Functions.Sum curve / float x.Length - center * slope, slope

[<Fact>]
[<Trait("Tier", "Slow")>]
let ``The form that samples the whole curve gives the answers of the other form`` () =
    let later = [| 3.25; 6.25; 12. |]
    let basis =
        HilbertSpaceBasis.ForLengthScales(
            smallestInput = 0.,
            largestInput = 12.,
            shortestLengthScale = 3.,
            longestLengthScale = 7.8
        )

    let curve =
        bayes {
            let! length = parameter "length" (InverseGamma(shape = 17., scale = 78.))
            let! sd = parameter "sd" (HalfNormal 1.)
            return! approximateGaussianProcess "trend" month basis length (sd * sd)
        }

    let observeWeight (level: Expr) (slope: Expr) (trend: ApproximateGaussianProcess) =
        bayes {
            let! noise = parameter "noise" (HalfNormal 0.2)
            let mean = level + slope * month + trend.Values
            do! observeValues "weight" (Normal(mean, noise)) weight
            let! _ = deterministic "expected" (level + slope * later + trend.At later)
            return ()
        }

    let whole =
        build (
            bayes {
                let! trend = curve
                let lineLevel, lineSlope = lineThrough month trend.Values
                let levelMean, slopeMean = 3.5 + lineLevel, 0.5 + lineSlope
                let! wholeLevel = parameter "whole level" (Normal(levelMean, 1.))
                let! wholeSlope = parameter "whole slope" (Normal(slopeMean, 0.3))
                let! level = deterministic "level" (wholeLevel - lineLevel)
                let! slope = deterministic "slope" (wholeSlope - lineSlope)
                do! observeWeight level slope trend
            }
        )

    let present =
        build (
            bayes {
                let! trend = curve
                let! level = parameter "level" (Normal(3.5, 1.))
                let! slope = parameter "slope" (Normal(0.5, 0.3))
                do! observeWeight level slope trend
            }
        )

    let token = TestContext.Current.CancellationToken
    let fit = whole.Sample(NutsOptions(7UL), cancellationToken = token)
    let other = present.Sample(NutsOptions(8UL), cancellationToken = token)

    let check name element =
        let first = fit[name].Summary(element, 0.9, token)
        let second = other[name].Summary(element, 0.9, token)
        let error = sqrt (first.MonteCarloStandardError ** 2. + second.MonteCarloStandardError ** 2.)
        Assert.InRange(abs (first.Mean - second.Mean), 0., 5. * error)

    for name in [ "level"; "slope"; "length"; "sd"; "noise" ] do
        check name 0

    for i in 0..2 do
        check "expected" i

    let spread name = fit[name].Summary(0, 0.9, token).StandardDeviation
    Assert.InRange(spread "whole level" / spread "level", 0., 0.5)

    // Predictions after the fit use the original level and slope with the curve alone.
    let rest = fit.PredictCurve("trend", later, token)["trend"]
    let level, slope = fit["level"].Draws(), fit["slope"].Draws()
    for i in 0..2 do
        let expected, curveDraws = fit["expected"].Draws(i), rest.Draws(i)
        for draw in 0 .. expected.Length - 1 do
            Assert.Equal(expected[draw], level[draw] + slope[draw] * later[i] + curveDraws[draw], 1e-10)

[<Fact>]
let ``The prior for a length scale has the probabilities in the guide`` () =
    let curves =
        bayes {
            let! length = parameter "length" (InverseGamma(shape = 17., scale = 65.))
            return length
        }

    let reciprocal = GammaDistribution(shape = 17., rate = 65.)
    let below = reciprocal.UpperProbability(1. / 2.5)
    let above = reciprocal.CumulativeProbability(1. / 6.5)
    Assert.Equal(0.025, below, 0.0005)
    Assert.Equal(0.027, above, 0.0005)
    let struct (model, _) = buildWith curves
    let draws = model.SamplePrior(4000, 7UL, TestContext.Current.CancellationToken)["length"]
    let share = draws.Probability(fun value -> value < 2.5)
    Assert.InRange(abs (share - below), 0., 5. * sqrt (below * (1. - below) / 4000.))
