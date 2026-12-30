// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.GeneralizedLeastSquaresTests

open System
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit

[<Fact>]
let ``correlated observations keep their order and scale`` () =
    let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 0.; 1.; 2. |]).Build()
    let spec = RegressionSpec(design, Response.Gaussian(ReadOnlySpan [| 1.; 5.; 4. |]), Link.Identity)
    let ids = [| 4; 6; 9 |]
    let matrix = NumericMatrix<float>([| 1.; 1.; 0.; 1.; 2.; 0.; 0.; 0.; 1. |], 3, 3)
    let covariance = ObservationCovariance(ReadOnlySpan ids, matrix.AsReadOnlyTensorSpan())

    let fit scale = GeneralizedLeastSquares.Fit(spec, ReadOnlySpan ids, covariance, scale).GetFitOrThrow()

    let known = fit CovarianceScale.Known
    Assert.Equal(7. / 3., known.Coefficients.AsReadOnlySpan()[1], 1e-10)
    let prediction = known.PredictiveCovariance(design, ReadOnlySpan ids, covariance)
    Assert.Equal(2.5, prediction[1, 1], 1e-10)
    Assert.Equal(25. / 6., (fit CovarianceScale.Estimated).Dispersion, 1e-10)

    Assert.Throws<ArgumentException>(
        "rowIds",
        fun () ->
            GeneralizedLeastSquares.Fit(spec, ReadOnlySpan [| 6; 4; 9 |], covariance, CovarianceScale.Known) |> ignore
    )
    |> ignore
