// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.UniformityTests

open System
open Axiotypic.Numerics
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Numerics.Statistics
open Xunit

[<Fact>]
let ``PIT values that crowd near the ends are rejected`` () =
    let values = [| 0.004; 0.61; 0.995; 0.002; 0.35; 0.998; 0.01; 0.985 |]
    let test = UniformityTest.PitValues values
    let largest = test.Contributions.ToArray() |> Array.indexed |> Array.maxBy snd |> fst

    Assert.True(test.PValue < 0.05)
    Assert.Equal(test.PValue, (UniformityTest.PitValues(Series.Create values)).PValue)
    Assert.Contains(values[largest], [ 0.004; 0.995; 0.002; 0.998; 0.01; 0.985 ])

[<Fact>]
let ``a band finds the sample that differs`` () =
    let rng = Philox 683
    let band = RankBand.Create(3, 100, rng)

    let samples =
        [|
            for sample in 0..2 do
                for _ in 1..100 -> rng.NextDouble() + (if sample = 1 then 0.5 else 0.0)
        |]

    let curves = band.Compare(ReadOnlySpan samples, rng)

    Assert.False curves.AreInside
    Assert.False(curves.IsInside 1)
    Assert.Equal(band.Points.Length, curves.GetCurve(1).Length)
