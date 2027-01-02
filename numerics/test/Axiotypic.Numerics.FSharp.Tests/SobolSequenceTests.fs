// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.SobolSequenceTests

open System
open Axiotypic.Numerics.RandomNumbers
open Xunit

[<Fact>]
let ``points occupy consecutive rows and a saved index resumes the sequence`` () =
    let sequence = SobolSequence(2)
    let points = Array.zeroCreate<float>(4 * sequence.Dimension)
    sequence.FillBlock(Span<float>(points, 0, 4))
    Assert.Equal<int64>(2L, sequence.NextIndex.Value)
    let resumed = SobolSequence(sequence.Dimension, startIndex = sequence.NextIndex.Value)
    resumed.Fill(Span<float>(points, 4, 4))
    Assert.Equal<float>([| 0.0; 0.0; 0.5; 0.5; 0.75; 0.25; 0.25; 0.75 |], points)
    Assert.Equal<int64>(4L, resumed.NextIndex.Value)
