// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.DistributionTests

open Axiotypic.Numerics
open Xunit

[<Fact>]
let ``a triangular distribution takes a low, a likely and a high estimate`` () =
    let cost = TriangularDistribution(low = 80., mode = 100., high = 150.)
    Assert.Equal(110., cost.Mean, 1e-12)
    // The upper tail is the square of 30, over 70 times 50.
    Assert.Equal(900. / 3500., cost.UpperProbability 120., 1e-15)
    Assert.Equal(150. - sqrt 350., cost.Quantile 0.9, 1e-12)

    let costs = cost.Sample(100, Philox(seed = 42))
    let rng = Philox(seed = 42)
    Assert.Equal<float>(Array.init 100 (fun _ -> cost.Sample rng), costs)

[<Fact>]
let ``a log-normal distribution comes from a mean and a spread, or from a range`` () =
    let income = LogNormalDistribution.FromMeanAndStandardDeviation(mean = 200., standardDeviation = 50.)
    Assert.Equal(200., income.Mean, 1e-11)
    Assert.Equal(50., income.StandardDeviation, 1e-11)

    let z = NormalDistribution.Standard.Quantile 0.95
    let demand = LogNormalDistribution((log 80. + log 150.) / 2., (log 150. - log 80.) / (2. * z))
    Assert.Equal(0.05, demand.CumulativeProbability 80., 1e-14)
    Assert.Equal(0.05, demand.UpperProbability 150., 1e-14)
    Assert.Equal(sqrt (80. * 150.), demand.Quantile 0.5, 1e-11)

[<Fact>]
let ``a prior can be checked before a model uses it`` () =
    let prior = BetaDistribution(alpha = 2., beta = 8.)
    let struct (low, high) = prior.GetInterval 0.9
    Assert.Equal(0.041, low, 5e-4)
    Assert.Equal(0.429, high, 5e-4)
    Assert.Equal(0.180, prior.Quantile 0.5, 5e-4)
    Assert.Equal(0.020, prior.UpperProbability 0.5, 5e-4)

[<Fact>]
let ``small probabilities and densities keep their digits`` () =
    let normal = NormalDistribution.Standard
    Assert.Equal(0., normal.Density 40.)
    Assert.Equal(-800.9189385332047, normal.LogDensity 40., 1e-12)
    Assert.Equal(1.1285122074235991e-19, normal.ProbabilityBetween(9., 10.), 1e-33)

[<Fact>]
let ``every distribution can be used through its base type`` () =
    let inputs: ContinuousDistribution list =
        [
            TriangularDistribution(0., 1., 2.)
            LogNormalDistribution(0., 1.)
            NormalDistribution(1., 2.)
            StudentTDistribution(degreesOfFreedom = 3., location = 1., scale = 2.)
            ExponentialDistribution(rate = log 2.)
            GammaDistribution(shape = 1., rate = log 2.)
            HalfStudentTDistribution(degreesOfFreedom = 1., scale = 1.)
            HalfNormalDistribution(scale = 1. / NormalDistribution.Standard.Quantile 0.75)
        ]

    for input in inputs do
        Assert.Equal(1., input.Quantile 0.5, 1e-14)
        Assert.Equal(0.5, input.ProbabilityBetween(input.Minimum, 1.), 1e-14)
