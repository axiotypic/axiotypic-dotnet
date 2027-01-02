// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.NameTests

open Axiotypic.Collections.Generic
open Xunit

// This function compiles only if the namespace has no type named Set, which would hide F#'s own.
let private largest (items: Set<int>) = Set.maxElement items

[<Fact>]
let ``F# sets keep their name when the namespace is open`` () =
    let items: Set<int> = Set.ofList [ 1; 2; 1 ]
    Assert.Equal(2, largest items)
    Assert.Equal(2, WrappedSet.CreateRange(items).Count)
