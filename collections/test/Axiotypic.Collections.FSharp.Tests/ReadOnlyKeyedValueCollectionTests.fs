// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.ReadOnlyKeyedValueCollectionTests

open System
open System.Text.Json
open Axiotypic.Collections.Generic
open Xunit

type private Codes(items: seq<int>, prefix: string) =
    inherit ReadOnlyKeyedValueCollection<string, int>(items, fun item -> prefix + string item)
    new() = Codes([], "json-")
    override _.GetKeyForItem item = prefix + string item

/// Takes over the keys and the selector of its source.
type private KeptCodes =
    inherit ReadOnlyKeyedValueCollection<string, int>
    val private Prefix: string

    new(items: seq<int>, prefix: string) =
        { inherit ReadOnlyKeyedValueCollection<string, int>(items, fun item -> prefix + string item); Prefix = prefix }

    new(source: KeptCodes) = { inherit ReadOnlyKeyedValueCollection<string, int>(source); Prefix = source.Prefix }

    override this.GetKeyForItem item = this.Prefix + string item

type private Names(items: seq<string | null>) =
    inherit
        ReadOnlyKeyedValueCollection<string, string | null>(
            items,
            fun item ->
                match item with
                | null -> "none"
                | name -> name
        )

    override _.GetKeyForItem _ = invalidOp "Not used."

[<Fact>]
let ``a key selector gives lookups and membership the same keys`` () =
    let items = Codes([ 1 ], "id-")
    Assert.Equal<string>([ "id-1" ], items.Keys)
    Assert.Equal<int>([ 1 ], items)
    Assert.True(items.Contains 1)
    Assert.Equal(1, items["id-1"])
    Assert.False(items.ContainsKey "1")

[<Fact>]
let ``a copy derives new keys or keeps those of its source`` () =
    let source = KeptCodes([ 1 ], "id-")
    let changed = KeptCodes(source, "x-")
    let kept = KeptCodes source
    Assert.Equal<string>([ "x-1" ], changed.Keys)
    Assert.True(changed.Contains 1)
    Assert.Equal<string>([ "id-1" ], kept.Keys)
    Assert.True(kept.Contains 1)

[<Fact>]
let ``JSON, repeated keys and null items use the selector`` () =
    let options = JsonSerializerOptions()
    options.Converters.Add(JsonKeyedValueCollectionConverter<Codes, string, int>())
    let read = nonNull (JsonSerializer.Deserialize<Codes>("[1]", options))
    Assert.Equal<string>([ "json-1" ], read.Keys)
    Assert.True(read.Contains 1)
    Assert.Throws<ArgumentException>(fun () -> Codes([ 1; 1 ], "id-") |> ignore) |> ignore
    let names = Names [ null; "a" ]
    Assert.True(names.Contains null)
    Assert.True(names.ContainsKey "none")
    Assert.True(names.Contains "a")
