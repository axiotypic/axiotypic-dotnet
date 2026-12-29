// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.MixedQuadratureTests

open System
open Axiotypic.Statistics.Modeling
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Numerics.Integration
open Axiotypic.Statistics.Regression
open Xunit

[<Fact>]
let ``yes or no answers of small groups accept a quadrature order`` () =
    let answers = [| 1; 1; 1; 0; 0; 0; 1; 1; 0; 0; 1; 1; 0; 1; 0; 0 |]
    let people = Array.init 16 (fun row -> row / 2)
    let ones = DesignMatrixBuilder(16).Intercept().Build()
    let person = GroupIndex.Create(Series.Create(people, name = "person"), Array.init 8 id)

    let spec = RegressionSpec(ones, Response.Binomial(ReadOnlySpan answers, 1), Link.Logit).WithVarying(person, ones)

    let fit =
        GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.AdaptiveQuadrature, quadratureOrder = 60).GetFitOrThrow()

    Assert.Equal(60, fit.QuadratureOrder)

    // Integrate the probability of each pair of answers over the people with the estimates of the fit.
    let intercept = fit.Coefficients[0]
    let deviation = sqrt fit.Varying[0].Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]]

    let pair first second =
        let probability answer x = 1.0 / (1.0 + exp (if answer = 1 then -x else x))

        Integrate.GaussHermite(
            Func<float, float>(fun x -> probability first x * probability second x),
            intercept,
            deviation,
            order = 200
        )

    let expected = Seq.init 8 (fun i -> log (pair answers[2 * i] answers[2 * i + 1])) |> Seq.sum
    Assert.Equal(expected, fit.LogLikelihood, 1e-6)

[<Fact>]
let ``a caller can choose the formula of the standard errors`` () =
    let answers = [| 1; 1; 1; 0; 0; 0; 1; 1; 0; 0; 1; 1; 0; 1; 0; 0 |]
    let people = Array.init 16 (fun row -> row / 2)
    let ones = DesignMatrixBuilder(16).Intercept().Build()
    let person = GroupIndex.Create(Series.Create(people, name = "person"), Array.init 8 id)
    let spec = RegressionSpec(ones, Response.Binomial(ReadOnlySpan answers, 1), Link.Logit).WithVarying(person, ones)

    let fit (options: MixedFitOptions) = GeneralizedLinearMixedModel.Fit(spec, options).GetFitOrThrow()
    let variance (fit: MixedModelFit) = fit.Covariance[ReadOnlySpan<nativeint> [| 0n; 0n |]]

    let usual = MixedFitOptions(Method = MixedModelMethod.AdaptiveQuadrature) |> fit

    let known =
        MixedFitOptions(
            Method = MixedModelMethod.AdaptiveQuadrature,
            CovarianceMethod = MixedCovarianceMethod.KnownVariances
        )
        |> fit

    Assert.Equal(MixedCovarianceMethod.Curvature, usual.CovarianceMethod)
    Assert.Equal(MixedCovarianceMethod.KnownVariances, known.CovarianceMethod)
    Assert.Equal(known.Coefficients[0], usual.Coefficients[0])
    Assert.NotEqual(variance known, variance usual)
