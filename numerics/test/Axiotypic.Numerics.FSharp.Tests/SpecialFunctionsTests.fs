// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.SpecialFunctionsTests

open System
open Axiotypic.Numerics
open Axiotypic.Statistics.Distributions
open Xunit

// The expected values come from mpmath with 50 digits.
[<Fact>]
let ``a gamma log density and its slope by shape use both functions`` () =
    let shape, rate, x = 2.5, 2.0, 1.5

    let logDensity = shape * log rate - SpecialFunctions.LogGamma shape + (shape - 1.0) * log x - rate * x

    let slope = log rate - SpecialFunctions.Digamma shape + log x
    Assert.Equal(-0.9436172569108093, logDensity, 1e-14)
    Assert.Equal(0.3954556480228665, slope, 1e-14)

[<Fact>]
let ``distributions give the functions that the guide lists`` () =
    let normal = NormalDistribution(0.0, 1.0)
    let half = 0.5 * Math.Sqrt 2.0
    Assert.Equal(0.017108313035133115, GammaDistribution(100.0, 1.0).CumulativeProbability 80.0, 1e-14)
    Assert.Equal(0.9828916869648668, GammaDistribution(100.0, 1.0).UpperProbability 80.0, 1e-13)
    Assert.Equal(0.47136993548501555, BetaDistribution(0.5, 20.0).CumulativeProbability 0.01, 1e-13)
    Assert.Equal(0.5204998778130465, 2.0 * normal.ProbabilityBetween(0.0, half), 1e-14)
    Assert.Equal(2.088487583762545e-45, 2.0 * normal.UpperProbability(10.0 * Math.Sqrt 2.0), 1e-57)
