// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open Axiotypic.Statistics.Bayesian

[<AutoOpen>]
module ModelDistributions =
    // Calls the conversion that DistributionInput has for the type of the argument. The compiler copies this into each
    // function below, so the signature file can leave it out.
    let inline input (value: ^Value) : DistributionInput =
        ((^Value or DistributionInput): (static member op_Implicit: ^Value -> DistributionInput) value)

    let inline normal mean standardDeviation = Normal(input mean, input standardDeviation)
    let inline halfNormal scale = HalfNormal(input scale)

    let inline logNormal logMean logStandardDeviation = LogNormal(input logMean, input logStandardDeviation)

    let inline studentT degreesOfFreedom location scale = StudentT(input degreesOfFreedom, input location, input scale)

    let inline halfStudentT degreesOfFreedom scale = HalfStudentT(input degreesOfFreedom, input scale)

    let inline gamma shape rate = Gamma(input shape, input rate)
    let inline inverseGamma shape scale = InverseGamma(input shape, input scale)
    let inline exponential rate = Exponential(input rate)
    let inline weibull shape scale = Weibull(input shape, input scale)
    let inline beta alpha beta = Beta(input alpha, input beta)
    let inline binomial probability = Binomial(input probability)
    let inline betaBinomial alpha beta = BetaBinomial(input alpha, input beta)
    let inline poisson rate = Poisson(input rate)

    let inline negativeBinomial mean precision = NegativeBinomial(input mean, input precision)
