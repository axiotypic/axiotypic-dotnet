// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.ValueSnapshotTests

open System
open Axiotypic.Collections.Generic
open Xunit

[<Fact>]
let ``copies, slices and filters of equal lists are equal`` () =
    let first = ValueList<int>([ 1; 2; 2; 3 ])
    let second = ValueList<int>([ 1; 2; 2; 3 ])

    Assert.True((first.ToReadOnlyValueList() = second.ToReadOnlyValueList()))
    Assert.Equal(hash (first.ToReadOnlyValueList()), hash (second.ToReadOnlyValueList()))

    let slice = first.Slice(1, 2).ToReadOnlyValueList()
    Assert.True((slice = second.Slice(1, 2).ToReadOnlyValueList()))

    let filtered = first.FindAll(fun item -> item > 1).ToReadOnlyValueList()
    let piped = second |> Seq.filter (fun item -> item > 1) |> _.ToReadOnlyValueList()
    Assert.True((filtered = piped))

    first[1] <- 20
    Assert.Equal<int>([ 2; 2 ], slice)
    Assert.Equal<int>([ 2; 2; 3 ], filtered)

[<Fact>]
let ``copies and filters of sets keep or take a comparer`` () =
    let ignoreCase = StringComparer.OrdinalIgnoreCase
    let first = [ "a"; "bb" ].ToReadOnlyValueSet ignoreCase
    let second = [ "BB"; "A" ].ToReadOnlyValueSet(comparer = ignoreCase)

    Assert.True((first.ToReadOnlyValueSet() = second.ToReadOnlyValueSet()))
    Assert.Equal(hash (first.ToReadOnlyValueSet()), hash (second.ToReadOnlyValueSet()))

    let long (names: seq<string>) =
        names |> Seq.filter (fun name -> name.Length = 2) |> _.ToReadOnlyValueSet(ignoreCase)

    Assert.True((long first = long second))
    Assert.False([ "a" ].ToReadOnlyValueSet(null).Contains "A")
