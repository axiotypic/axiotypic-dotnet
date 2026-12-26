// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.DistributionTests

open Axiotypic.Numerics
open Axiotypic.Numerics.Distributions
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
let ``both distributions can be used through their base type`` () =
    let inputs: ContinuousDistribution list = [ TriangularDistribution(0., 1., 2.); LogNormalDistribution(0., 1.) ]

    for input in inputs do
        Assert.Equal(1., input.Quantile 0.5)

[<Fact>]
let ``log densities compare two distributions on the same values`` () =
    let changes = [| 0.1; -0.4; 0.7; 45. |]
    let normal = changes |> Array.sumBy NormalDistribution.Standard.LogDensity
    let t = changes |> Array.sumBy (StudentTDistribution(degreesOfFreedom = 3.).LogDensity)
    Assert.Equal(-1016.5057541328187, normal, 1e-11)
    Assert.Equal(-17.449095503719192, t, 1e-13)

[<Fact>]
let ``a Poisson distribution answers questions about counts`` () =
    let calls = PoissonDistribution(mean = 6.)
    // The probability of k is exp(-6) times the k-th power of 6, over the factorial of k.
    let probabilities = Array.scan (fun p k -> p * 6. / float k) (exp -6.) [| 1..100 |]
    Assert.Equal(probabilities[10], calls.Probability 10, 1e-15)
    Assert.Equal(Array.sum probabilities[11..], calls.UpperProbability 10, 1e-15)
    Assert.Equal(Array.sum probabilities[10..], calls.UpperProbability 9, 1e-15)
    Assert.Equal(12, calls.UpperQuantile 0.01)

    let hours = calls.Sample(1000, Philox(seed = 42))
    let rng = Philox(seed = 42)
    Assert.Equal<int>(Array.init 1000 (fun _ -> rng.NextPoisson 6.), hours)

[<Fact>]
let ``log probabilities compare two distributions on the same counts`` () =
    let counts = [| 3; 0; 5; 300 |]
    let logLikelihood (d: DiscreteDistribution) = counts |> Array.sumBy d.LogProbability
    let few, many = PoissonDistribution 2., PoissonDistribution 52.
    Assert.Equal(0., few.Probability 300)
    Assert.True(System.Double.IsFinite(logLikelihood few))
    Assert.True(logLikelihood few < logLikelihood many)
