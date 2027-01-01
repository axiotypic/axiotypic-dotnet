// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Bayesian.FSharp.Tests.ModelAveragingTests

open Axiotypic.Statistics.Bayesian
open Xunit

[<Theory>]
[<InlineData(1, 2.5, 0.5)>]
[<InlineData(1, 3.5, 0.5)>]
[<InlineData(2, 2.5, 0.7281273)>]
[<InlineData(2, 3.5, 0.5579436)>]
let ``Growth paths and model probabilities agree with quadrature`` batches lower (reference: float) =
    let models = [| Growth.linear batches; Growth.capped batches lower |]
    let result = ModelAverage.Predict(models, 65536, 82303UL, cancellationToken = TestContext.Current.CancellationToken)
    let probability = (nonNull result.Probabilities)["capped"]
    Assert.Equal(reference, probability, 0.01)
    let paths = nonNull result.Predictions
    let height = paths["height"].Draws(0)
    let later = paths["height"].Draws(1)
    let potential = paths["potential"].Draws(0)
    let future = paths["potential"].Draws(1)
    let count = paths.Models |> Seq.filter ((=) "capped") |> Seq.length
    Assert.Equal(probability, float count / float paths.Draws, 1. / float paths.Draws)

    for i in 0 .. paths.Draws - 1 do
        Assert.Equal(6. * potential[i], 5. * future[i], 1e-12)

        match paths.Models[i] with
        | "linear" ->
            Assert.Equal(potential[i], height[i])
            Assert.Equal(future[i], later[i])
        | "capped" ->
            Assert.InRange(later[i], lower, lower + 2.)
            Assert.Equal(min potential[i] later[i], height[i])
        | unexpected -> failwith $"Unexpected model {unexpected}"
