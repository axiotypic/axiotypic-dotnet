// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.JsonComparerTests

open System
open System.Collections.Generic
open System.Text.Json
open System.Text.Json.Serialization.Metadata
open Axiotypic.Collections.Generic
open Xunit

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``a converter chooses the comparer of what it reads`` described =
    let options = JsonSerializerOptions()

    if described then options.TypeInfoResolver <- DefaultJsonTypeInfoResolver().WithValueCollections()

    options.Converters.Add(JsonReadOnlyValueDictionaryConverter<string, int>(StringComparer.OrdinalIgnoreCase))
    options.Converters.Add(JsonReadOnlySortedValueDictionaryConverter<string, int>(comparer = StringComparer.Ordinal))
    options.Converters.Add(JsonReadOnlyValueSetConverter<string>(comparer = StringComparer.OrdinalIgnoreCase))

    let map = nonNull (JsonSerializer.Deserialize<ReadOnlyValueDictionary<string, int>>("""{"a":1,"A":2}""", options))
    let sorted =
        nonNull (JsonSerializer.Deserialize<ReadOnlySortedValueDictionary<string, int>>("""{"a":1,"B":2}""", options))
    let set = nonNull (JsonSerializer.Deserialize<ReadOnlyValueSet<string>>("""["a","A"]""", options))

    Assert.Equal<KeyValuePair<string, int>>([ KeyValuePair("a", 2) ], map)
    Assert.Equal<string>([ "B"; "a" ], sorted.Keys)
    Assert.True(set.Contains "A")
    Assert.Equal(1, set.Count)

[<Fact>]
let ``a null comparer is the default`` () =
    let options = JsonSerializerOptions()
    options.Converters.Add(JsonReadOnlyValueSetConverter<string>(comparer = null))
    Assert.Equal(2, (nonNull (JsonSerializer.Deserialize<ReadOnlyValueSet<string>>("""["a","A"]""", options))).Count)
