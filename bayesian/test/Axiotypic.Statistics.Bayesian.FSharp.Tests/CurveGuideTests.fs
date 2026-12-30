// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Runs the F# code in two guides: bayesian/Curves.md, under "Fit an approximate curve", and bayesian/Priors.md, under
/// "Use an inverse gamma prior for a length scale".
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
    // The prior probability is 0.045, and eight ages say little about the length scale.
    Assert.InRange(outside, 0.005, 0.085)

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
