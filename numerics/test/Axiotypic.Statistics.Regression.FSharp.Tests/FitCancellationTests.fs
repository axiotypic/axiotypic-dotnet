// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.FitCancellationTests

open System
open System.Threading
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Regression
open Xunit

[<Fact>]
let ``ordinary and recorded fits accept named settings with or without a token`` () =
    use source = new CancellationTokenSource()
    let token = source.Token
    let design = DesignMatrixBuilder(6).Intercept().Build()
    let y = ReadOnlySpan [| 1; 2; 3; 4; 7; 8 |]
    let counts = RegressionSpec(design, Response.Poisson(y), Link.Log)
    let binomial = RegressionSpec(design, Response.Binomial(y, 10), Link.Logit)
    let group = GroupIndex.Create(Series.Create([| 0; 0; 1; 1; 2; 2 |], name = "group"), [| 0; 1; 2 |])
    let mixed = counts.WithVarying(group, design)
    let options = CountFitOptions(MaxIterations = 80)
    let settings = MixedFitOptions(Preliminary = options)

    let original = GeneralizedLinearModel.Fit(counts).GetFitOrThrow()
    let fit = GeneralizedLinearModel.Fit(counts, token).GetFitOrThrow()
    Assert.Equal(original.LogLikelihood, fit.LogLikelihood)

    let before = GeneralizedLinearModel.FitPoisson(counts, maxIterations = 80)
    let after = GeneralizedLinearModel.FitPoisson(counts, maxIterations = 80, cancellationToken = token)
    Assert.Equal(before.GetFitOrThrow().Iterations, after.GetFitOrThrow().Iterations)

    let recorded = GeneralizedLinearModel.FitPoisson(counts, options = options, cancellationToken = token)
    Assert.Equal(original.LogLikelihood, recorded.GetFitOrThrow().LogLikelihood)

    let logistic = GeneralizedLinearModel.FitBinomial(binomial, token, tolerance = 1e-9)
    let saved = GeneralizedLinearModel.FitBinomial(binomial, options, token)
    Assert.Equal(logistic.GetFitOrThrow().LogLikelihood, saved.GetFitOrThrow().LogLikelihood)

    let old = GeneralizedLinearMixedModel.Fit(mixed, method = MixedModelMethod.Laplace)
    let current = GeneralizedLinearMixedModel.Fit(mixed, token, method = MixedModelMethod.Laplace)
    Assert.Equal(old.GetFitOrThrow().LogLikelihood, current.GetFitOrThrow().LogLikelihood)

    let reference = GeneralizedLinearMixedModel.Fit(mixed, settings)
    let result = GeneralizedLinearMixedModel.Fit(mixed, options = settings, cancellationToken = token)
    Assert.Equal(reference.GetFitOrThrow().ProjectedGradientNorm, result.GetFitOrThrow().ProjectedGradientNorm)

    source.Cancel()
    let error =
        Assert.Throws<OperationCanceledException>(fun () ->
            GeneralizedLinearMixedModel.Fit(mixed, settings, token) |> ignore)
    Assert.Equal(token, error.CancellationToken)
