// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.GaussianConditioningTests

open System
open System.Numerics.Tensors
open Axiotypic.Numerics
open Axiotypic.Numerics.Conditioning
open Axiotypic.Numerics.LinearAlgebra
open Xunit

let private span (values: double array) = ReadOnlySpan values

let private rows (values: double array array) = NumericMatrix values

let private linear mean covariance design offset errorCovariance observation =
    let covariance = (rows covariance).AsReadOnlyTensorSpan()
    let design = (rows design).AsReadOnlyTensorSpan()
    let errorCovariance = (rows errorCovariance).AsReadOnlyTensorSpan()
    GaussianConditioning.Linear(span mean, &covariance, &design, span offset, &errorCovariance, span observation)

let private joint mean covariance crossCovariance observationMean observationCovariance observation =
    let covariance = (rows covariance).AsReadOnlyTensorSpan()
    let cross = (rows crossCovariance).AsReadOnlyTensorSpan()
    let variance = (rows observationCovariance).AsReadOnlyTensorSpan()
    GaussianConditioning.Joint(span mean, &covariance, &cross, span observationMean, &variance, span observation)

// A tensor span takes its indexes in a span. F# cannot pass them one by one.
let private entry (result: GaussianCovarianceResult) row column =
    result.Covariance[ReadOnlySpan [| nativeint row; nativeint column |]]

let private checkCovariance (expected: double array array) result (tolerance: double) =
    for i in 0 .. expected.Length - 1 do
        for j in 0 .. expected.Length - 1 do
            Assert.Equal(expected[i][j], entry result i j, tolerance)

let private prior = [| [| 4.; 1. |]; [| 1.; 2. |] |]

[<Fact>]
let ``observe one of two coordinates by either description`` () =
    // Observing the first coordinate as 5 with error variance 1 has gain [4/5, 1/5].
    let byDesign = linear [| 0.; 0. |] prior [| [| 1.; 0. |] |] [| 0. |] [| [| 1. |] |] [| 5. |]
    let byBlocks = joint [| 0.; 0. |] prior [| [| 4. |]; [| 1. |] |] [| 0. |] [| [| 5. |] |] [| 5. |]

    for result in [ byDesign; byBlocks ] do
        Assert.Equal(GaussianConditioningStatus.Success, result.Status)
        Assert.Equal<double>([| 5. |], result.Residual.ToArray())
        Assert.Equal(4., result.Mean[0], 1e-12)
        Assert.Equal(1., result.Mean[1], 1e-12)
        checkCovariance [| [| 0.8; 0.2 |]; [| 0.2; 1.8 |] |] result 1e-12
        Assert.Equal(-4.223657489421723, result.LogDensity, 1e-12)

[<Fact>]
let ``find the covariance before there is a reading`` () =
    let covariance = (rows prior).AsReadOnlyTensorSpan()
    let design = (rows [| [| 1.; 0. |] |]).AsReadOnlyTensorSpan()
    let errorCovariance = (rows [| [| 1. |] |]).AsReadOnlyTensorSpan()
    let cross = (rows [| [| 4. |]; [| 1. |] |]).AsReadOnlyTensorSpan()
    let variance = (rows [| [| 5. |] |]).AsReadOnlyTensorSpan()
    let byDesign = GaussianConditioning.LinearCovariance(&covariance, &design, &errorCovariance)
    let byBlocks = GaussianConditioning.JointCovariance(&covariance, &cross, &variance)
    checkCovariance [| [| 0.8; 0.2 |]; [| 0.2; 1.8 |] |] byDesign 1e-12
    checkCovariance [| [| 0.8; 0.2 |]; [| 0.2; 1.8 |] |] byBlocks 1e-12

[<Fact>]
let ``use one result as the start of the next observation`` () =
    let first = linear [| 0.; 0. |] prior [| [| 1.; 0. |] |] [| 0. |] [| [| 1. |] |] [| 5. |]
    let covariance = first.Covariance
    let design = (rows [| [| 1.; 1. |] |]).AsReadOnlyTensorSpan()
    let errorCovariance = (rows [| [| 2. |] |]).AsReadOnlyTensorSpan()
    // The sum has mean 5 + 1 = 6 with the offset, and variance 0.8 + 2 * 0.2 + 1.8 + 2 = 5.
    let second =
        GaussianConditioning.Linear(first.Mean, &covariance, &design, span [| 1. |], &errorCovariance, span [| 11. |])
    Assert.Equal(5., second.Residual[0], 1e-12)
    Assert.Equal(5., second.Mean[0], 1e-12)
    Assert.Equal(3., second.Mean[1], 1e-12)
    checkCovariance [| [| 0.6; -0.2 |]; [| -0.2; 1.0 |] |] second 1e-12

[<Fact>]
let ``only a separate error survives a large variance`` () =
    // 1e16 + 1 rounds to 1e16, so the blocks describe an observation without error.
    let large = [| [| 1e16 |] |]
    let byDesign = linear [| 0. |] large [| [| 1. |] |] [| 0. |] [| [| 1. |] |] [| 2. |]
    let byBlocks = joint [| 0. |] large large [| 0. |] large [| 2. |]
    Assert.Equal(1., entry byDesign 0 0, 1e-12)
    Assert.Equal(0., entry byBlocks 0 0)

[<Fact>]
let ``match on the reason for a failure`` () =
    let describe (result: GaussianConditioningResult) =
        match result.Status with
        | GaussianConditioningStatus.Success -> $"mean {result.Mean[0]}"
        | GaussianConditioningStatus.InvalidCovariance -> "impossible"
        | GaussianConditioningStatus.SingularInnovation -> "already certain"
        | GaussianConditioningStatus.LossOfPrecision -> "unreliable"
        | status -> failwith $"Unknown status {status}."

    let observe variance error reading =
        linear [| 0. |] [| [| variance |] |] [| [| 1. |] |] [| 0. |] [| [| error |] |] [| reading |]

    Assert.Equal("mean 1", describe (observe 1. 1. 2.))
    Assert.Equal("impossible", describe (observe 1. -0.5 2.))
    Assert.Equal("already certain", describe (observe 0. 0. 0.))
    Assert.Equal("unreliable", describe (observe Double.MaxValue Double.MaxValue 2.))

    let failed = observe 0. 0. 0.
    Assert.False failed.Succeeded
    Assert.Throws<InvalidOperationException>(fun () -> failed.LogDensity |> ignore) |> ignore

    let error = Assert.Throws<NumericsArgumentException>(fun () -> observe 1. 1. nan |> ignore)

    Assert.Equal("observation", error.ParamName)

[<Fact>]
let ``fit a line with a prior on its coefficients`` () =
    // The exact posterior is a ratio of integers with this divisor. Least squares gives 3.95 and 0.2285.
    let divisor = 20_014_030_003.

    let fit =
        linear
            [| 0.; 0. |]
            [| [| 10_000.; 0. |]; [| 0.; 10_000. |] |]
            [| [| 1.; 10. |]; [| 1.; 20. |]; [| 1.; 30. |] |]
            [| 0.; 0.; 0. |]
            [| [| 3.; 0.; 0. |]; [| 0.; 3.; 0. |]; [| 0.; 0.; 3. |] |]
            [| 6.09; 8.81; 10.66 |]

    Assert.Equal(3.947243788, fit.Mean[0], 1e-8)
    Assert.Equal(0.2286180744, fit.Mean[1], 1e-8)

    let expected =
        [|
            [| 140_000_030_000. / divisor; -6_000_000_000. / divisor |]
            [| -6_000_000_000. / divisor; 300_030_000. / divisor |]
        |]

    checkCovariance expected fit 1e-12
