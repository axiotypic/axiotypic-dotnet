// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.HaltonSequenceTests

open System
open Axiotypic.Numerics.RandomNumbers
open Xunit

[<Fact>]
let ``a saved index resumes at the next row`` () =
    let sequence = HaltonSequence(2)
    let rows = Array.zeroCreate<float>(2 * sequence.Dimension)
    sequence.Fill(Span<float>(rows))
    Assert.Equal<float>([| 0.0; 0.0; 0.5; 1.0 / 3.0 |], rows)

    let resumed = HaltonSequence(sequence.Dimension, startIndex = sequence.NextIndex.Value)
    let point = Array.zeroCreate<float> resumed.Dimension
    resumed.Fill(Span<float>(point))
    Assert.Equal<float>([| 0.25; 2.0 / 3.0 |], point)
