// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Modeling.FSharp.Tests.PredictionTests

open System
open Axiotypic.Statistics.Modeling
open Xunit

[<Fact>]
let ``Log odds and probability are independent of the number of trials`` () =
    let design = DesignMatrixBuilder(2).Intercept().Build()
    let spec = RegressionSpec(design, Response.Binomial([| 6; 1 |], [| 20; 5 |]), Link.Logit)
    let logOdds = log (3. / 7.)
    let beta = design.Schema.BindCoefficients(ReadOnlySpan [| logOdds |])
    let eta = spec.LinearPredictor(beta)
    let p = Array.map spec.InverseLink eta
    Assert.Equal<float>([| logOdds; logOdds |], eta)
    Assert.All(p, fun value -> Assert.Equal(0.3, value, 1e-12))
    Assert.Equal<float>(spec.PredictMean(beta), p)
    Assert.Equal(0., spec.InverseLink(-1000.))
    Assert.Equal(1., spec.InverseLink(1000.))

[<Fact>]
let ``The linear predictor uses the offsets of the requested rows`` () =
    let design = DesignMatrixBuilder(2).Intercept().Build()
    let beta = design.Schema.BindCoefficients(ReadOnlySpan [| 0.5 |])
    let gaussian = RegressionSpec(design, Response.Gaussian([| 1.; 2. |]), Link.Identity, Offset.Fixed([| 1.; -2. |]))
    let mu = gaussian.LinearPredictor(beta)
    Assert.Equal<float>([| 1.5; -1.5 |], mu)
    Assert.Equal<float>(gaussian.PredictMean(beta), Array.map gaussian.InverseLink mu)

    let poisson = RegressionSpec(design, Response.Poisson([| 2; 4 |]), Link.Log, Offset.LogExposure([| 2.; 4. |]))
    let rows = design.Schema.Transform(1)
    let exposure = Offset.LogExposure([| 3. |])
    let eta = poisson.LinearPredictor(rows, beta, exposure)
    Assert.Equal(0.5 + log 3., eta[0], 1e-12)
    Assert.Equal(3. * exp 0.5, poisson.InverseLink(eta[0]), 1e-12)
    Assert.Equal<float>(poisson.PredictMean(rows, beta, exposure), Array.map poisson.InverseLink eta)
    Assert.Throws<ArgumentException>("offset", fun () -> poisson.LinearPredictor(rows, beta) |> ignore) |> ignore
