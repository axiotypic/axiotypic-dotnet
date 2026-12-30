// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.MultipleComparisonsTests

open System
open Axiotypic.Statistics
open Xunit

[<Fact>]
let ``Holm adjusts p-values in the order of the input`` () =
    let adjusted = MultipleComparisons.Holm(ReadOnlySpan [| 0.01; 0.04; 0.03 |])
    Assert.Equal<float>([| 0.03; 0.06; 0.06 |], adjusted |> Array.map (fun p -> Math.Round(p, 12)))

[<Fact>]
let ``Holm refuses a missing p-value`` () =
    Assert.Throws<ArgumentOutOfRangeException>(fun () ->
        MultipleComparisons.Holm(ReadOnlySpan [| 0.01; nan |]) |> ignore)
    |> ignore
