// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.PValueAdjustmentTests

open System
open Axiotypic.DataFrames
open Axiotypic.Numerics
open Axiotypic.Statistics
open Xunit

let private values = [| 0.01; 0.04; 0.03 |]

[<Fact>]
let ``Adjusted p-values keep the order of the input`` () =
    let independent = PValueAdjustment.BenjaminiHochberg(ReadOnlySpan values)
    let dependent = PValueAdjustment.BenjaminiYekutieli(Series.Create values)
    let holm = PValueAdjustment.Holm(ReadOnlySpan values)

    for expected, actual in Array.zip [| 0.03; 0.04; 0.04 |] independent do
        Assert.Equal(expected, actual, 1e-15)

    for expected, actual in Array.zip [| 0.055; 0.22 / 3.; 0.22 / 3. |] dependent do
        Assert.Equal(expected, actual, 1e-15)

    for expected, actual in Array.zip [| 0.03; 0.06; 0.06 |] holm do
        Assert.Equal(expected, actual, 1e-15)

[<Fact>]
let ``A missing p-value is refused`` () =
    Assert.Throws<NumericsArgumentException>(fun () ->
        PValueAdjustment.BenjaminiHochberg(ReadOnlySpan [| 0.1; nan |]) |> ignore)
    |> ignore

    Assert.Throws<NumericsArgumentException>(fun () -> PValueAdjustment.Holm(ReadOnlySpan [| 0.1; nan |]) |> ignore)
    |> ignore
