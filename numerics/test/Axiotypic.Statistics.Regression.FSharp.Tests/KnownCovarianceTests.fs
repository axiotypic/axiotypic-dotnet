// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.Regression.FSharp.Tests.KnownCovarianceTests

open System
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Regression
open Xunit

let private matrix =
    NumericMatrix [| [| 4.; 2.; 0.; 0. |]; [| 2.; 5.; 2.; 0. |]; [| 0.; 2.; 2.; 1. |]; [| 0.; 0.; 1.; 3. |] |]

let private spec =
    let design = DesignMatrixBuilder().Intercept().Continuous("x", ReadOnlySpan [| 0.; 1.; 2.; 4. |]).Build()

    let offset = Offset.Fixed(ReadOnlySpan [| 0.; 1.; 0.; 2. |])
    RegressionSpec(design, Response.Gaussian(ReadOnlySpan [| 1.; 4.; 4.; 9. |]), Link.Identity, offset)

let private fit covariance scale =
    GeneralizedLeastSquares.Fit(spec, covariance, scale, TestContext.Current.CancellationToken).GetFitOrThrow()

[<Fact>]
let ``correlated errors change the slope and its error`` () =
    // The fractions are worked by hand. Ordinary least squares gives a slope of 51/35.
    let view = matrix.AsReadOnlyTensorSpan()
    let covariance = ObservationCovariance.Full &view
    let known = fit covariance CovarianceScale.Known
    Assert.Equal(13. / 17., known.Coefficients[0], 1e-10)
    Assert.Equal(134. / 85., known.Coefficients[1], 1e-10)
    Assert.Equal(sqrt (29. / 85.), known.StandardErrors[1], 1e-10)
    Assert.Equal(29. / 85., known.Covariance[ReadOnlySpan [| 1n; 1n |]], 1e-10)
    Assert.Equal(Nullable 1., known.Scale)

    let estimated = fit covariance CovarianceScale.Estimated
    Assert.Equal(134. / 85., estimated.Coefficients[1], 1e-10)
    Assert.Equal(11. / 170., estimated.Scale.Value, 1e-10)
    Assert.Equal(sqrt (29. / 85. * 11. / 170.), estimated.StandardErrors[1], 1e-10)

[<Fact>]
let ``a triangle or the variances are enough`` () =
    let view = matrix.AsReadOnlyTensorSpan()
    let lower = ObservationCovariance.Full(&view, Triangle.Lower)
    Assert.Equal(134. / 85., (fit lower CovarianceScale.Known).Coefficients[1], 1e-10)

    let independent = ObservationCovariance.Diagonal(ReadOnlySpan [| 4.; 5.; 2.; 3. |])
    // The weighted slope of these rows is 19/13.
    Assert.Equal(19. / 13., (fit independent CovarianceScale.Known).Coefficients[1], 1e-10)

[<Fact>]
let ``an impossible covariance is an error`` () =
    let impossible = NumericMatrix [| [| 1.; 2. |]; [| 2.; 1. |] |]

    Assert.Throws<ArgumentException>(
        "matrix",
        fun () ->
            let view = impossible.AsReadOnlyTensorSpan()
            ObservationCovariance.Full &view |> ignore
    )
    |> ignore
