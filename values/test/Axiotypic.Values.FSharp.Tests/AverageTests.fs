// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.AverageTests

open System
open System.Linq
open Axiotypic.Values
open Axiotypic.Values.TestValues
open Xunit

let private values = [| AddableInt32Value.op_Explicit 1; AddableInt32Value.op_Explicit 2 |]

[<Fact>]
let ``the mean of integers keeps its fraction`` () =
    Assert.Equal(1.5, values.Average(fun v -> int v))
    Assert.Equal(1.5, values |> Seq.averageBy (fun v -> float (int v)))
    Assert.Equal(1.5, ValueCollectionExtensions.Average(ReadOnlySpan values, (fun v -> int v)))
    Assert.Equal(1.5m, ValueCollectionExtensions.Average(ReadOnlySpan values, (fun v -> decimal (int v))))

[<Fact>]
let ``the older average returns the type of the wrapper`` () =
    Assert.Equal(1, values.AveragePrimitives<AddableInt32Value, int, double>())
