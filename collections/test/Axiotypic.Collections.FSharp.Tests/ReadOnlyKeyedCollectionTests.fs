// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.ReadOnlyKeyedCollectionTests

open System
open System.Collections
open System.Collections.Generic
open System.Collections.ObjectModel
open Axiotypic.Collections.Generic
open Xunit

type private PrefixedStrings() =
    inherit KeyedCollection<string, string>()

    override _.GetKeyForItem item =
        let separator = item.IndexOf(':', StringComparison.Ordinal)
        if separator >= 0 then item.Substring(0, separator) else item

type private Numbers() =
    inherit KeyedCollection<int, int>()
    override _.GetKeyForItem item = item

[<Fact>]
let ``same-type string keys and items distinguish membership from key lookup`` () =
    let owner = PrefixedStrings()
    owner.Add "k1:v1"
    owner.Add "k2:v2"
    let view = ReadOnlyKeyedCollection<string, string>(owner)

    Assert.True(view.Contains "k1:v1")
    Assert.False(view.Contains "k1")

    Assert.True(view.ContainsKey "k1")
    Assert.False(view.ContainsKey "k1:v1")

    let found, value = view.TryGetValue "k2"
    Assert.True found
    Assert.Equal("k2:v2", value)

    let missingFound, missingValue = view.TryGetValue "k2:v2"
    Assert.False missingFound
    Assert.Null missingValue

    Assert.Equal("k1:v1", view[0])
    Assert.Equal("k1:v1", view.Item(index = 0))
    Assert.Equal("k2:v2", view["k2"])
    Assert.Equal("k2:v2", view.Item(key = "k2"))

    Assert.Throws<KeyNotFoundException>(fun () -> view["missing"] |> ignore) |> ignore
    Assert.Throws<KeyNotFoundException>(fun () -> view.Item(key = "missing") |> ignore) |> ignore

    let nullKeyError =
        Assert.Throws<ArgumentNullException>(fun () -> view.ContainsKey(Unchecked.defaultof<string>) |> ignore)

    Assert.Equal("key", nullKeyError.ParamName)

    let nullTryError =
        Assert.Throws<ArgumentNullException>(fun () -> view.TryGetValue(Unchecked.defaultof<string>) |> ignore)

    Assert.Equal("key", nullTryError.ParamName)

    owner.Add "k3:v3"
    Assert.Equal(3, view.Count)
    Assert.True(view.ContainsKey "k3")
    Assert.True(view.Contains "k3:v3")

[<Fact>]
let ``integer keys out of positional order separate index and key lookup`` () =
    let owner = Numbers()
    owner.Add 77
    owner.Add 0
    let view = ReadOnlyKeyedCollection<int, int>(owner)

    Assert.Equal(77, view.Item(index = 0))
    Assert.Equal(0, view.Item(index = 1))
    Assert.Equal(0, view.Item(key = 0))
    Assert.Equal(77, view.Item(key = 77))

    Assert.True(view.ContainsKey 0)
    Assert.True(view.ContainsKey 77)
    Assert.False(view.ContainsKey 1)

    let found, value = view.TryGetValue 0
    Assert.True found
    Assert.Equal(0, value)

    let missingFound, missingValue = view.TryGetValue 1
    Assert.False missingFound
    Assert.Equal(0, missingValue)

    Assert.Throws<KeyNotFoundException>(fun () -> view.Item(key = 1) |> ignore) |> ignore
    Assert.Throws<ArgumentOutOfRangeException>(fun () -> view.Item(index = 77) |> ignore) |> ignore

[<Fact>]
let ``interface writes throw without changing the owner`` () =
    let owner = PrefixedStrings()
    owner.Add "k1:v1"
    owner.Add "k2:v2"
    let view = ReadOnlyKeyedCollection<string, string>(owner)
    let genericList: IList<string> = view
    let nonGenericList: IList = view

    Assert.Throws<NotSupportedException>(fun () -> genericList[0] <- "k3:v3") |> ignore
    Assert.Throws<NotSupportedException>(fun () -> genericList.Add "k3:v3") |> ignore
    Assert.Throws<NotSupportedException>(fun () -> genericList.Clear()) |> ignore
    Assert.Throws<NotSupportedException>(fun () -> genericList.Insert(0, "k3:v3")) |> ignore
    Assert.Throws<NotSupportedException>(fun () -> genericList.Remove "k1:v1" |> ignore) |> ignore
    Assert.Throws<NotSupportedException>(fun () -> genericList.RemoveAt 0) |> ignore

    Assert.Throws<NotSupportedException>(fun () -> nonGenericList[0] <- "k3:v3") |> ignore
    Assert.Throws<NotSupportedException>(fun () -> nonGenericList.Add "k3:v3" |> ignore) |> ignore
    Assert.Throws<NotSupportedException>(fun () -> nonGenericList.Clear()) |> ignore
    Assert.Throws<NotSupportedException>(fun () -> nonGenericList.Insert(0, "k3:v3")) |> ignore
    Assert.Throws<NotSupportedException>(fun () -> nonGenericList.Remove "k1:v1") |> ignore
    Assert.Throws<NotSupportedException>(fun () -> nonGenericList.RemoveAt 0) |> ignore

    Assert.Equal<string>([ "k1:v1"; "k2:v2" ], owner)
