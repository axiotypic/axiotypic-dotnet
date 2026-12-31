// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.DistributionTests

open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Distributions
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

    let demand = LogNormalDistribution.FromInterval(lower = 80., upper = 150., level = 0.9)
    Assert.Equal(0.05, demand.CumulativeProbability 80., 1e-14)
    Assert.Equal(0.05, demand.UpperProbability 150., 1e-14)
    Assert.Equal(sqrt (80. * 150.), demand.Quantile 0.5, 1e-11)

[<Fact>]
let ``a Weibull lifetime gives the chance of surviving past a given age`` () =
    let lifetime = WeibullDistribution(shape = 2., scale = 10.)
    Assert.Equal(exp -0.25, lifetime.UpperProbability 5., 1e-15)
    Assert.Equal(10. * sqrt (log 2.), lifetime.Quantile 0.5, 1e-14)
    Assert.Equal(10., lifetime.UpperQuantile(exp -1.), 1e-14)

[<Fact>]
let ``a range with a known probability gives other distributions too`` () =
    let wait = GammaDistribution.FromInterval(1., 8., 0.9)
    Assert.Equal(2.904320645906003, wait.Shape, 1e-12)
    let struct (low, high) = wait.GetInterval 0.9
    Assert.Equal(1., low, 1e-13)
    Assert.Equal(8., high, 1e-12)

    let share = BetaDistribution.FromInterval(0.1, 0.4, 0.9)
    Assert.Equal(0.9, share.ProbabilityBetween(0.1, 0.4), 1e-14)

    let change = StudentTDistribution.FromInterval(4., -5., 5., 0.9)
    Assert.Equal(0., change.Location)
    Assert.Equal(0.05, change.UpperProbability 5., 1e-15)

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
            WeibullDistribution(shape = 2., scale = 1. / sqrt (log 2.))
            GammaDistribution(shape = 1., rate = log 2.)
            HalfStudentTDistribution(degreesOfFreedom = 1., scale = 1.)
            HalfNormalDistribution(scale = 1. / NormalDistribution.Standard.Quantile 0.75)
        ]

    for input in inputs do
        Assert.Equal(1., input.Quantile 0.5, 1e-14)
        Assert.Equal(0.5, input.ProbabilityBetween(input.Minimum, 1.), 1e-14)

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
let ``a binomial distribution answers questions about successes`` () =
    let faults = BinomialDistribution(trials = 100, probability = 0.05)
    Assert.Equal(100, faults.Trials)
    Assert.Equal(0.05, faults.SuccessProbability)
    // Each probability is the one before it times (101 - k) / k and the odds of a fault.
    let next p k = p * float (101 - k) / float k * (0.05 / 0.95)
    let probabilities = Array.scan next (0.95 ** 100.) [| 1..100 |]
    Assert.Equal(probabilities[10], faults.Probability 10, 1e-15)
    Assert.Equal(Array.sum probabilities[10..], faults.UpperProbability 9, 1e-15)
    Assert.Equal(11, faults.UpperQuantile 0.01)

    let boxes = faults.Sample(1000, Philox(seed = 42))
    let rng = Philox(seed = 42)
    Assert.Equal<int>(Array.init 1000 (fun _ -> rng.NextBinomial(100, 0.05)), boxes)

[<Fact>]
let ``a hypergeometric distribution answers questions about draws without replacement`` () =
    let hearts = HypergeometricDistribution(population = 52, successes = 13, draws = 5)
    let struct (fewest, most) = hearts.Support
    Assert.Equal((0, 5), (fewest, most))
    Assert.Equal(1.25, hearts.Mean, 1e-15)
    // There are 2,598,960 hands, and 1,287 of them have five hearts.
    Assert.Equal(1287. / 2598960., hearts.Probability 5, 1e-18)
    Assert.Equal(1., Seq.sumBy hearts.Probability (seq { fewest..most }), 1e-15)
    let hands = hearts.Sample(1000, Philox(seed = 42))
    Assert.All(hands, fun count -> Assert.InRange(count, fewest, most))

    Assert.Throws<System.ArgumentOutOfRangeException>(fun () ->
        HypergeometricDistribution(population = 10, successes = 11, draws = 5) |> ignore)
    |> ignore

[<Fact>]
let ``a negative binomial distribution answers questions about counts that vary more`` () =
    let visits = NegativeBinomialDistribution(mean = 6., precision = 3.)
    Assert.Equal(3., visits.Precision)
    Assert.Equal(18., visits.Variance, 1e-14)
    // Three successes have probability 1/27. Each probability is the one before it times (k + 2) / k and 2/3.
    let next p k = p * float (k + 2) / float k * (2. / 3.)
    let probabilities = Array.scan next (1. / 27.) [| 1..200 |]
    Assert.Equal(probabilities[0], visits.Probability 0, 1e-15)
    Assert.Equal(probabilities[10], visits.Probability 10, 1e-15)
    Assert.Equal(Array.sum probabilities[11..], visits.UpperProbability 10, 1e-15)
    Assert.Equal(19, visits.UpperQuantile 0.01)

    let years = visits.Sample(1000, Philox(seed = 42))
    let rng = Philox(seed = 42)
    Assert.Equal<int>(Array.init 1000 (fun _ -> visits.Sample rng), years)
    Assert.All(years, fun count -> Assert.True(count >= 0))

    Assert.Throws<System.ArgumentOutOfRangeException>(fun () ->
        NegativeBinomialDistribution(mean = 6., precision = 0.) |> ignore)
    |> ignore

[<Fact>]
let ``log probabilities compare two distributions on the same counts`` () =
    let counts = [| 3; 0; 5; 300 |]
    let logLikelihood (d: DiscreteDistribution) = counts |> Array.sumBy d.LogProbability
    let few, many = PoissonDistribution 2., PoissonDistribution 52.
    Assert.Equal(0., few.Probability 300)
    Assert.True(System.Double.IsFinite(logLikelihood few))
    Assert.True(logLikelihood few < logLikelihood many)

[<Fact>]
let ``multinomial groups keep their totals and independent streams`` () =
    let first = MultinomialDistribution.FromWeights(7, System.ReadOnlySpan [| 2.; 3. |])
    let second = MultinomialDistribution(5, System.ReadOnlySpan [| 0.; 0.75; 0.25 |])
    let product = ProductMultinomialDistribution(first, second)
    Assert.Equal(0.290304, first.Probability(System.ReadOnlySpan [| 3; 4 |]), 1e-12)
    Assert.Equal(0., product.Covariance(1, 3))
    let sample = product.SampleByGroup(seed = 42UL, run = 7L)
    Assert.Equal(7, sample[0] + sample[1])
    Assert.Equal(5, sample[3] + sample[4])
    Assert.Equal<int>(sample, product.SampleByGroup(seed = 42UL, run = 7L))
    Assert.Throws<System.ArgumentException>(fun () -> second.Conditional(1, System.ReadOnlySpan [| 0 |]) |> ignore)
    |> ignore

[<Fact>]
let ``The studentized range takes the number of groups and the degrees of freedom`` () =
    let range = StudentizedRangeDistribution(groups = 3, degreesOfFreedom = 12.)
    Assert.Equal((3, 12.), (range.Groups, range.DegreesOfFreedom))

    // SciPy 1.18.1 gives 3.772928965727.
    Assert.Equal(3.772928965727, range.UpperQuantile 0.05, 1e-9)
    Assert.Equal(0.05, range.UpperProbability(range.UpperQuantile 0.05), 1e-14)
