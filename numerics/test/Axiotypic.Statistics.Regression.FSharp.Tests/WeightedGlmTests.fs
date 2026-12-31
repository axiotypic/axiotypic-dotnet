// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.WeightedGlmTests

open System
open System.IO
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit

let private line (x: float array) = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan x).Build()

// F# ignores closed, so the last case stands for any type that the compiler does not know about.
let private describe (result: ExtendedGlmResult) =
    match result with
    | :? ExtendedGlmResult.Fitted as fitted -> Ok fitted.Fit
    | :? ExtendedGlmResult.Failure as failure -> Error failure
    | other -> failwith $"unknown result {other.GetType()}"

[<Fact>]
let ``frequencies repeat rows and precisions scale them`` () =
    // Three observations of 2 and one of 6 have the mean 3 and the sum of squares 12 over 3 degrees of freedom.
    let design = DesignMatrixBuilder(2).Intercept().Build()
    let response = Response.Gaussian(ReadOnlySpan [| 2.; 6. |])

    let fit weights =
        GlmSpec.Create(design, response, MeanLink.Identity, VarianceLaw.Constant, weights = weights)
        |> Glm.Fit
        |> describe
        |> Result.defaultWith (fun failure -> failwith (string failure))

    let repeated = fit (ObservationWeights.Frequency(ReadOnlySpan [| 3; 1 |]))
    Assert.Equal(3., repeated.Coefficients[0], 1e-12)
    Assert.Equal((4L, 3L), (repeated.ObservationCount, repeated.DegreesOfFreedom))
    Assert.Equal(4., repeated.Dispersion.Value, 1e-12)
    Assert.Equal(1., repeated.Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]], 1e-12)

    // The same numbers as precisions leave two observations and one degree of freedom.
    let precise = fit (ObservationWeights.Precision(ReadOnlySpan [| 3.; 1. |]))
    Assert.Equal(3., precise.Coefficients[0], 1e-12)
    Assert.Equal((2L, 1L), (precise.ObservationCount, precise.DegreesOfFreedom))
    Assert.Equal(12., precise.Dispersion.Value, 1e-12)
    Assert.Equal(3., precise.Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]], 1e-12)
    Assert.Null precise.Ordinary

[<Fact>]
let ``a model without weights is the ordinary fit`` () =
    let successes = ReadOnlySpan [| 1; 3; 6; 9 |]
    let spec = RegressionSpec(line [| 0.; 1.; 2.; 3. |], Response.Binomial(successes, 10), Link.Logit)
    let token = TestContext.Current.CancellationToken
    let expected = GeneralizedLinearModel.FitBinomial(spec, CountFitOptions(), token).GetFitOrThrow()
    let fit = Glm.Fit(GlmSpec.From spec, CountFitOptions(), token).GetFitOrThrow()
    let ordinary = Assert.IsType<BinomialFit> fit.Ordinary
    Assert.Equal(expected.GetCoefficientTest 1, ordinary.GetCoefficientTest 1)
    Assert.Equal(Nullable expected.LogLikelihood, fit.LogLikelihood)
    use stream = new MemoryStream()
    ordinary.Save stream
    stream.Position <- 0L
    let loaded = GeneralizedLinearModel.Load<BinomialFit> stream
    Assert.Equal(expected.GetCoefficientTest 1, loaded.GetCoefficientTest 1)
    Assert.Equal(expected.LogLikelihood, loaded.LogLikelihood)

[<Fact>]
let ``a failure keeps its reason and its model`` () =
    // The group with x = 1 has no events, so the best estimate of its log rate is minus infinity.
    let events = Response.Poisson(ReadOnlySpan [| 4; 6; 0 |])
    let weights = ObservationWeights.Frequency(ReadOnlySpan [| 2; 1; 5 |])

    let spec = GlmSpec.Create(line [| 0.; 0.; 1. |], events, MeanLink.Log, VarianceLaw.Poisson, weights = weights)

    let result = Glm.Fit spec

    match describe result with
    | Error failure ->
        Assert.Equal(ExtendedGlmError.Separated, failure.Error)
        Assert.Same(spec, failure.Specification)
        Assert.True(failure.Iterations.HasValue)
    | Ok _ -> failwith "Expected a failure."

    let thrown = Assert.Throws<InvalidOperationException>(fun () -> result.GetFitOrThrow() |> ignore)
    Assert.Contains("no finite maximum", thrown.Message, StringComparison.Ordinal)

[<Fact>]
let ``a missing weight is reported and a wrong one throws`` () =
    let design = line [| 0.; 1.; 2. |]
    let response = Response.Gaussian(ReadOnlySpan [| 1.; 2.; 4. |])
    let weights = ObservationWeights.Precision(ReadOnlySpan [| 1.; nan; 2. |])

    match GlmSpec.From(RegressionSpec(design, response, Link.Identity), weights) |> Glm.Fit |> describe with
    | Error failure ->
        Assert.Equal(ExtendedGlmError.MissingData, failure.Error)
        Assert.Equal(MissingObservation("precision", 1), Assert.Single failure.Missing)
    | Ok _ -> failwith "Expected a failure."

    Assert.Throws<ArgumentException>(
        "precisions",
        (fun () -> ObservationWeights.Precision(ReadOnlySpan [| 0. |]) |> ignore)
    )
    |> ignore

    Assert.Throws<ArgumentException>(
        "link",
        (fun () -> GlmSpec.Create(design, response, MeanLink.Log, VarianceLaw.Constant) |> ignore)
    )
    |> ignore

// These calls were possible before GlmSpec existed, with the same names.
[<Fact>]
let ``named arguments of the ordinary calls still compile`` () =
    let design = line [| 0.; 1.; 2.; 3. |]
    let exposure = Offset.LogExposure(exposure = ReadOnlySpan [| 1.; 2.; 1.; 2. |])
    let counts = Response.Poisson(counts = ReadOnlySpan [| 1; 5; 4; 12 |])
    let poisson = RegressionSpec(design = design, response = counts, link = Link.Log, offset = exposure)
    let limited = GeneralizedLinearModel.FitPoisson(spec = poisson, maxIterations = 50, tolerance = 1e-9)
    let token = TestContext.Current.CancellationToken
    let recorded =
        GeneralizedLinearModel.FitPoisson(spec = poisson, options = CountFitOptions(), cancellationToken = token)
    let fit = limited.GetFitOrThrow()
    Assert.Equal(fit.Deviance, recorded.GetFitOrThrow().Deviance)
    let predicted = fit.PredictMean(rows = design, offset = exposure)
    Assert.Equal<float array>(poisson.PredictMean(fit.Coefficients), predicted)
    Array.iter2 (fun mean prediction -> Assert.Equal(mean, prediction, 1e-12)) (fit.FittedValues.ToArray()) predicted

    let outcomes = Response.Binomial(successes = ReadOnlySpan [| 1; 2; 4; 4 |], trials = 5)
    let binomial = RegressionSpec(design = design, response = outcomes, link = Link.Logit)
    let direct = GeneralizedLinearModel.FitBinomial(spec = binomial, maxIterations = 50, tolerance = 1e-9)
    let common = GeneralizedLinearModel.Fit(spec = binomial, cancellationToken = token)
    Assert.Equal(direct.GetFitOrThrow().Deviance, common.GetFitOrThrow().Deviance)

    let scores = Response.Gaussian(values = ReadOnlySpan [| 1.; 4.; 4.; 8. |])
    let gaussian = RegressionSpec(design = design, response = scores, link = Link.Identity)
    Assert.Equal(2, GeneralizedLinearModel.FitGaussian(spec = gaussian).GetFitOrThrow().Rank)
