// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.ArrayBuilderTests

#nowarn "57" // These tests exercise the experimental builder itself.

open System
open System.Collections.Generic
open Axiotypic.Collections.Memory
open Xunit

[<Fact>]
let ``AddRange accepts each kind of input`` () =
    let mutable builder = new ArrayBuilder<int>(1, rentFromPool = true)

    try
        builder.AddRange [| 1; 2 |]
        builder.AddRange [ 3; 4 ]
        builder.AddRange(List<int>([ 5 ]))
        builder.AddRange(ReadOnlySpan<int>([| 6 |]))
        builder.AddRange(Span<int>([| 7 |]))
        builder.AddRange(ArraySegment<int>([| 7; 8 |], 1, 1))
        builder.AddRange(seq { 9..10 })
        builder.AddRange builder.WrittenSpan

        let items = builder.DrainToMemory()
        Assert.Equal<int>([| yield! [ 1..10 ]; yield! [ 1..10 ] |], items.ToArray())
        Assert.Equal(0, builder.Count)
    finally
        builder.Dispose()

[<Fact>]
let ``AddRange checks an array of a more derived type for null`` () =
    let build (items: string[]) =
        let mutable builder = new ArrayBuilder<obj>(1)
        builder.AddRange items
        builder.ToArray()

    Assert.Equal<obj>([| box "a"; box "b" |], build [| "a"; "b" |])

    let error = Assert.Throws<ArgumentNullException>(fun () -> build (Unchecked.defaultof<string[]>) |> ignore)

    Assert.Equal("items", error.ParamName)
