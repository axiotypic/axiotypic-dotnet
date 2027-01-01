// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.ConstructorTests

open System
open System.Collections.Generic
open Axiotypic.Collections.Generic
open Xunit

type private Names(names: HashSet<string>, ownership: CollectionOwnership) =
    inherit ReadOnlyValueSet<string>(names, ownership)

type private Scores(scores: List<int>, ownership: CollectionOwnership) =
    inherit ReadOnlyValueCollection<int>(scores, ownership)

type private Tags(tags: HashSet<int>, ownership: CollectionOwnership) =
    inherit ValueSet<int>(tags, ownership)

type private Copied(items: List<int>) =
    inherit ListCollection<int>(items :> seq<int>)

[<Fact>]
let ``a list takes a capacity by name and starts empty`` () =
    let list = ListCollection<int>(capacity = 10)
    Assert.Empty list
    Assert.Equal(10, list.EnsureCapacity 0)

    Assert.Throws<ArgumentOutOfRangeException>("capacity", (fun () -> ListCollection<int>(capacity = -1) |> ignore))
    |> ignore

[<Fact>]
let ``a null comparer selects default equality`` () =
    Assert.True(ListCollection<string>([ "a" ]).Contains("a", null))
    Assert.False(ReadOnlyListCollection<string>([ "a" ]).Contains("A", null))

[<Fact>]
let ``a subclass copies a list or set, or takes it over`` () =
    let scores = List<int>([ 1 ])
    let copied = Scores(scores, CollectionOwnership.Copy)
    let owner = Scores(scores, CollectionOwnership.Transfer)
    let cast = Copied scores
    scores.Add 2
    Assert.Equal<int>([ 1 ], copied)
    Assert.Equal<int>([ 1; 2 ], owner)
    Assert.Equal<int>([ 1 ], cast)

    let names = HashSet<string>([ "a" ], StringComparer.OrdinalIgnoreCase)
    let copied = Names(names, CollectionOwnership.Copy)
    let owner = Names(names, CollectionOwnership.Transfer)
    names.Add "b" |> ignore
    Assert.Equal<string>([ "a" ], copied)
    Assert.True(copied.Contains "A")
    Assert.True(owner.Contains "B")

    let tags = HashSet<int>([ 1 ])
    let copied = Tags(tags, CollectionOwnership.Copy)
    let owner = Tags(tags, CollectionOwnership.Transfer)
    tags.Add 2 |> ignore
    Assert.Equal(1, copied.Count)
    Assert.Equal(2, owner.Count)
