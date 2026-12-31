// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.MachineLearning.FSharp.Tests.PrincipalComponentsTests

open System
open System.Numerics.Tensors
open System.Threading
open Axiotypic.MachineLearning
open Xunit

let private matrix columns (data: float[]) =
    Tensor.Create(data, ReadOnlySpan<nativeint>([| nativeint (data.Length / columns); nativeint columns |]))

/// Reads a matrix row by row.
let private values (data: Tensor<float>) =
    let flat = Array.zeroCreate<float>(int data.FlattenedLength)
    data.FlattenTo(flat.AsSpan())
    flat

let private near (expected: float) (actual: float) = Assert.Equal(expected, actual, 1e-14)

[<Fact>]
let ``one component reconstructs points on a line and projects a new row`` () =
    let rows = matrix 2 [| 0.; 0.; 1.; 1.; 2.; 2. |]
    let fitted = Transforms.PrincipalComponents(count = 1).Fit rows
    near (4. / 3.) fitted.ExplainedVariances[0]
    near fitted.TotalVariance fitted.ExplainedVariances[0]
    Assert.Equal<float>([| 1.; 1. |], fitted.Means.ToArray())

    for entry in fitted.GetAxis(0).ToArray() do
        near (sqrt 0.5) entry

    rows |> fitted.Transform |> fitted.Reconstruct |> values |> Array.iter2 near [| 0.; 0.; 1.; 1.; 2.; 2. |]

    fitted.Transform(matrix 2 [| 3.; 3. |]) |> values |> Array.iter2 near [| sqrt 8. |]

[<Fact>]
let ``a standardized matrix can be reduced and used by a model`` () =
    // The second column is 100 times the first, so both standardize to the same values and one component is enough. Its
    // values are -√3, 0 and √3. They are evenly spaced like the targets, so least squares fits the targets exactly.
    let x = matrix 2 [| 1.; 100.; 2.; 200.; 3.; 300. |]
    let scaler = Transforms.Standardize().Fit x
    let components = Transforms.PrincipalComponents(1).Fit(scaler.Transform x)
    Assert.Equal(2., components.TotalVariance, 1e-14)
    let reduce = scaler.Transform >> components.Transform
    let model = Regressors.OrdinaryLeastSquares().Fit(reduce x, [| 1.; 2.; 3. |])
    let predictions = model.Predict(matrix 2 [| 5.; 500. |] |> reduce)
    Assert.Equal(5., predictions[0], 1e-12)

[<Fact>]
let ``an extreme new row does not change the fit`` () =
    let training = matrix 2 [| 0.; 1.; 2.; 2.; 4.; 7.; 5.; 3. |]
    let fitted = Transforms.PrincipalComponents(1).Fit training
    let means, axis = fitted.Means.ToArray(), fitted.GetAxis(0).ToArray()
    let before = fitted.Transform training |> values
    fitted.Transform(matrix 2 [| 1e12; -1e12 |]) |> ignore
    Assert.Equal<float>(means, fitted.Means.ToArray())
    Assert.Equal<float>(axis, fitted.GetAxis(0).ToArray())
    Assert.Equal<float>(before, fitted.Transform training |> values)

[<Fact>]
let ``rows that do not determine the components are refused`` () =
    let line = matrix 2 [| 0.; 0.; 1.; 1.; 2.; 2. |]
    Assert.Throws<ArgumentOutOfRangeException>(fun () -> Transforms.PrincipalComponents 0 |> ignore) |> ignore

    for count in [ 2; 3 ] do
        Assert.Throws<InvalidOperationException>(fun () -> Transforms.PrincipalComponents(count).Fit line |> ignore)
        |> ignore

    let infinite = matrix 1 [| 0.; infinity |]
    Assert.Throws<ArgumentException>(fun () -> Transforms.PrincipalComponents(1).Fit infinite |> ignore) |> ignore

[<Fact>]
let ``a canceled fit throws`` () =
    let canceled = CancellationToken(canceled = true)
    let plan = Transforms.PrincipalComponents 1

    Assert.Throws<OperationCanceledException>(fun () -> plan.Fit(matrix 1 [| 0.; 1. |], canceled) |> ignore) |> ignore
