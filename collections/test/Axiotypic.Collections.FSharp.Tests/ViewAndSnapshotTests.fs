// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.ViewAndSnapshotTests

open System.Collections.Generic
open System.Collections.ObjectModel
open Axiotypic.Collections.Generic
open Xunit

[<Fact>]
let ``a list view follows the list and a snapshot does not`` () =
    let list = ListCollection<int>([ 1; 2 ])
    let snapshot = list.CreateSnapshot()
    let view = ReadOnlyCollection<int>(list)
    let frameworkView = (list :> IList<int>).AsReadOnly()
    list.Add 3
    Assert.Equal<int>([ 1; 2 ], snapshot)
    Assert.Equal<int>([ 1; 2; 3 ], view)
    Assert.Equal<int>([ 1; 2; 3 ], frameworkView)

[<Fact>]
let ``a dictionary view follows the dictionary and a snapshot does not`` () =
    let counts = ValueDictionary<string, int>()
    counts["a"] <- 1
    let snapshot = counts.CreateSnapshot()
    let view = ReadOnlyDictionary<string, int>(counts)
    let frameworkView = (counts :> IDictionary<string, int>).AsReadOnly()
    counts["a"] <- 2
    Assert.Equal(1, snapshot["a"])
    Assert.Equal(2, view["a"])
    Assert.Equal(2, frameworkView["a"])

[<Fact>]
let ``a set view follows the set and a copy does not`` () =
    let set = WrappedSet<int>([ 1 ])
    let copy = ReadOnlyValueSet<int>(set)
    let view = set.AsReadOnly()
    set.Add 2 |> ignore
    Assert.Equal(1, copy.Count)
    Assert.Equal(2, view.Count)
