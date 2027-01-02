// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.SetWrappingTests

open System
open System.Collections.Generic
open Axiotypic.Collections.Generic
open Xunit

let private count (items: IReadOnlySet<'T>) = items.Count

[<Fact>]
let ``a function that takes a read-only set accepts both mutable sets`` () =
    Assert.Equal(2, count (ValueSet<int>([ 1; 2; 2 ])))
    Assert.Equal(2, count (WrappedSet.CreateRange [ 1; 2; 2 ]))

[<Fact>]
let ``a wrapper follows its source and a copy does not`` () =
    let source = HashSet<string>([ "a" ], StringComparer.OrdinalIgnoreCase)
    let wrapper = WrappedSet.Wrap source
    let view = ReadOnlyWrappedSet.Wrap source
    let copy = WrappedSet.CreateRange source
    let ignoringCase = WrappedSet.CreateRange(source, StringComparer.OrdinalIgnoreCase)
    let fixedCopy = ReadOnlyWrappedSet.CreateRange(items = source, comparer = source.Comparer)
    source.Add "b" |> ignore

    Assert.True(wrapper.Contains "B")
    Assert.True(view.Contains "B")
    Assert.Equal<string>([ "a" ], copy)
    Assert.False(copy.Contains "A")
    Assert.Equal<string>([ "a" ], ignoringCase)
    Assert.True(ignoringCase.Contains "A")
    Assert.Equal<string>([ "a" ], fixedCopy)
    Assert.True(fixedCopy.Contains "A")

[<Fact>]
let ``a view follows both mutable sets`` () =
    let values = ValueSet<int>([ 1 ])
    let wrapped = WrappedSet.CreateRange [ 1 ]
    let views = [ ReadOnlyWrappedSet.Wrap values; ReadOnlyWrappedSet.Wrap wrapped ]
    values.Add 2 |> ignore
    wrapped.Add 2 |> ignore
    Assert.All(views, (fun view -> Assert.Equal(2, view.Count)))
