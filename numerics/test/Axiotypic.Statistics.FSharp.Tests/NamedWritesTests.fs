// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.NamedWritesTests

open System
open System.Collections.Generic
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Xunit

let private values = [| 0.0; 10.0; 20.0; 30.0 |]

/// The linear quantiles at 0.1 and 0.9 are at positions 0.3 and 2.7.
let private checkRequested (actual: float array) =
    Assert.Equal(2, actual.Length)
    Assert.Equal(3.0, actual[0], 1e-12)
    Assert.Equal(27.0, actual[1], 1e-12)

[<Fact>]
let ``named probabilities are read and survive`` () =
    let p = [| 0.1; 0.9 |]
    let q = Array.zeroCreate<float> 2
    Stats.Quantiles<float>(ReadOnlySpan values, probabilities = ReadOnlySpan p, destination = Span q)
    checkRequested q

    let padded = [| 0.0; -1.0; 10.0; -1.0; 20.0; -1.0; 30.0 |]
    let strided = ReadOnlyTensorSpan(padded, [| 4n |], [| 2n |])
    Array.Clear q
    Stats.Quantiles<float>(strided, probabilities = ReadOnlySpan p, destination = Span q)
    checkRequested q

    checkRequested ((Series.Wrap values).Quantiles<float>(ReadOnlySpan p))
    Assert.Equal<float>([| 0.1; 0.9 |], p)

[<Fact>]
let ``WriteCutPoints writes equally spaced cuts`` () =
    let q = Array.zeroCreate<float> 2
    Stats.WriteCutPoints<float>(ReadOnlySpan values, Span q)
    Assert.Equal<float>([| 10.0; 20.0 |], q)

    let padded = [| 0.0; -1.0; 10.0; -1.0; 20.0; -1.0; 30.0 |]
    let strided = ReadOnlyTensorSpan(padded, [| 4n |], [| 2n |])
    Array.Clear q
    Stats.WriteCutPoints<float>(strided, destination = Span q)
    Assert.Equal<float>([| 10.0; 20.0 |], q)

    let middle = Array.zeroCreate<float> 1
    Stats.WriteCutPoints<int, float>(ReadOnlySpan [| 1; 2 |], Span middle)
    Assert.Equal<float>([| 1.5 |], middle)

[<Fact>]
let ``an existing call still writes to its second argument`` () =
    let p = [| 0.1; 0.9 |]
    Stats.Quantiles<float>(ReadOnlySpan values, Span p)
    Assert.Equal<float>([| 10.0; 20.0 |], p)

[<Fact>]
let ``only the median in place sorts the values`` () =
    let data = [| 3; 1; 2 |]
    Assert.Equal(2, Stats.Median<int>(ReadOnlySpan data))
    Assert.Equal<int>([| 3; 1; 2 |], data)

    Assert.Equal(2, Stats.MedianInPlace<int, int, Comparer<int>>(Span data, Comparer<int>.Default))
    Assert.Equal<int>([| 1; 2; 3 |], data)

    let padded = [| 3; -1; 1; -1; 2 |]
    let strided = TensorSpan(padded, [| 3n |], [| 2n |])
    Assert.Equal(2, Stats.MedianInPlace<int, int, Comparer<int>>(strided, comparer = Comparer<int>.Default))
    Assert.Equal<int>([| 1; -1; 2; -1; 3 |], padded)
