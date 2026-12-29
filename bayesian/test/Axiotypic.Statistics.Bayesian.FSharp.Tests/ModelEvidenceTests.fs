// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ModelEvidenceTests

open System
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Modeling
open Xunit

let private estimate (model: Model) draws seed =
    model.Compile().EstimateEvidence(draws, seed, "identity", cancellationToken = TestContext.Current.CancellationToken)

let private identify (model: Model) name (keys: string array) scale =
    model.IdentifyObservations(ObservationTarget(name, ReadOnlySpan keys, scale, "previous batches"))

[<Fact>]
let ``Integrated normal likelihoods give the exact model probability`` () =
    let marginal (mean: float) (variance: float) =
        let model = Model()
        model.Parameter("ancillary", Normal(0., 1.)) |> ignore
        let deviation = sqrt variance
        model.Observe("y", Normal(mean, deviation), [| 10. |])
        identify model "y" [| "reading" |] "cm"
        estimate model 1024 82206UL

    let first = marginal 8. 10.
    let second = marginal 10. 25.
    Assert.Equal(0.5641803271417954, first.ProbabilityAgainst(second, 0.5).Value, 1e-12)

[<Fact>]
let ``Prior draws give model probabilities only when the weights pass`` () =
    let run (mean: float) (deviation: float) (noise: float) seed =
        let model = Model()
        let theta = model.Parameter("theta", Normal(mean, deviation))
        model.Observe("y", Normal(theta, noise), [| 10. |])
        identify model "y" [| "reading" |] "cm"
        estimate model 65536 seed

    let first = run 8. 1. 3. 82201UL
    let second = run 10. 4. 3. 82202UL
    Assert.Equal(0.5641803271417954, first.ProbabilityAgainst(second, 0.5).Value, 0.004)
    Assert.True(first.LogEvidenceStandardError > 0.)
    let narrow = run 10. 4. 1e-8 82204UL
    Assert.False(narrow.Passed)
    Assert.True(narrow.Batches[0].Weights.MaximumWeight > 0.99)
    Assert.False(first.ProbabilityAgainst(narrow, 0.5).HasValue)

[<Fact>]
let ``The second batch is conditional on the first`` () =
    let run split =
        let model = Model()
        let rate = model.Parameter("rate", Beta(2., 3.))

        let observe name keys (values: int array) =
            model.Observe(name, Binomial(rate), Response.Binomial(ReadOnlySpan values, 1))
            identify model name keys "success"

        if split then
            observe "start" [| "a"; "b" |] [| 1; 0 |]
            observe "next" [| "c" |] [| 1 |]
        else
            observe "all" [| "a"; "b"; "c" |] [| 1; 0; 1 |]

        estimate model 32768 82203UL

    let together = run false
    let split = run true
    Assert.Equal(together.LogEvidence, split.LogEvidence, 1e-12)
    Assert.Equal(together.LogEvidenceStandardError, split.LogEvidenceStandardError, 1e-12)
    Assert.Equal(3. / 7., exp split.Batches[1].LogIncrement, 0.008)
    Assert.Equal(3. / 35., exp together.LogEvidence, 0.002)
    Assert.Throws<ArgumentException>(fun () -> split.ProbabilityAgainst(together, 0.5) |> ignore) |> ignore

[<Fact>]
let ``Whitening the offsets as well as the design restores the original density`` () =
    let whiten a b = [| a / 2.; (2. * b - a / 2.) / sqrt 11. |]
    let y = whiten 3. -1.
    let h = whiten 1. 1.
    let b = whiten 1. -1.
    let model = Model()
    model.Parameter("ancillary", Normal(0., 1.)) |> ignore
    let mutable mean = 1.
    let mutable variance = 1.

    for i in 0..1 do
        let name = $"reading{i}"
        let location = h[i] * mean + b[i]
        let innovation = 1. + variance * h[i] * h[i]
        let deviation = sqrt innovation
        model.Observe(name, Normal(location, deviation), [| y[i] |])
        identify model name [| name |] "standardized"
        mean <- mean + variance * h[i] / innovation * (y[i] - location)
        variance <- variance / innovation

    let result =
        model
            .Compile()
            .EstimateEvidence(1024, 82206UL, "whitened", cancellationToken = TestContext.Current.CancellationToken)

    Assert.Equal(15. / 16., mean, 1e-12)
    Assert.Equal(11. / 16., variance, 1e-12)
    Assert.Equal(-3.630421427529236, result.LogEvidence - log 11. / 2., 1e-12)
