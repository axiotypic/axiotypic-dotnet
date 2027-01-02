// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Collections.FSharp.Tests.LookupComparerTests

open System
open System.Collections.Generic
open Axiotypic.Collections.Generic
open Xunit

let private ignoreCase = StringComparer.OrdinalIgnoreCase

[<Fact>]
let ``an edited copy of a dictionary keeps its lookup rules`` () =
    let source = ReadOnlyValueDictionary<string, int>(dict [ "id", 1 ], StringComparer.OrdinalIgnoreCase)

    let edits = source.CreateMutableCopy()
    edits["ID"] <- 2
    let result = edits.CreateSnapshot()

    Assert.Equal(KeyValuePair("id", 2), Assert.Single result)
    Assert.Equal(2, result["ID"])
    Assert.Equal(1, source["id"])
    Assert.Same(source.Comparer, result.Comparer)

[<Fact>]
let ``an edited copy of a set keeps its lookup rules`` () =
    let source = ReadOnlyValueSet<string>([ "id" ], ignoreCase)
    let edits = source.CreateMutableCopy()
    Assert.False(edits.Add "ID")
    Assert.True(edits.Add "other")
    let result = edits.CreateSnapshot()

    Assert.Equal(2, result.Count)
    Assert.True(result.Contains "OTHER")
    Assert.Equal(1, source.Count)

[<Fact>]
let ``named arguments select each constructor`` () =
    let first = ReadOnlyValueDictionary<string, int>([ KeyValuePair("a", 1) ], comparer = ignoreCase)

    let readOnly = first :> IReadOnlyDictionary<string, int>
    let dictionary = first :> IDictionary<string, int>
    let items = ReadOnlyValueSet<string>([ "a" ], ignoreCase) :> IReadOnlySet<string>

    Assert.True(ValueDictionary<string, int>(source = first, comparer = first.Comparer).ContainsKey "A")
    Assert.True(ValueDictionary<string, int>(source = dictionary, comparer = first.Comparer).ContainsKey "A")
    Assert.True(ValueDictionary<string, int>(collection = readOnly, comparer = first.Comparer).ContainsKey "A")
    Assert.True(ValueSet<string>(set = items, comparer = ignoreCase).Contains "A")
    Assert.True(ReadOnlyValueSet<string>(set = items, comparer = ignoreCase).Contains "A")
    Assert.Same(ignoreCase, ValueDictionary<string, int>(collection = [], comparer = ignoreCase).Comparer)
    Assert.Same(ignoreCase, ValueSet<string>(set = [], comparer = ignoreCase).Comparer)

[<Fact>]
let ``positional arguments need no cast`` () =
    let first = ReadOnlyValueDictionary<string, int>(dict [ "a", 1 ], ignoreCase)
    Assert.Same(ignoreCase, ValueDictionary<string, int>(first, first.Comparer).Comparer)
    Assert.Same(ignoreCase, ValueDictionary<string, int>([], ignoreCase).Comparer)
    Assert.Same(ignoreCase, ValueSet<string>([], ignoreCase).Comparer)
    Assert.Same(ignoreCase, ValueSet<string>([ "a" ], ignoreCase).Comparer)

[<Fact>]
let ``a null comparer selects the default`` () =
    let set = ValueSet<string>([ "a" ], ignoreCase)
    Assert.False(ValueSet<string>(set, null).Contains "A")
    Assert.False(ReadOnlyValueSet<string>(set.CreateSnapshot(), null).Contains "A")
    Assert.Same(EqualityComparer<string>.Default, ValueSet<string>(set = [], comparer = null).Comparer)
    Assert.Same(
        EqualityComparer<string>.Default,
        ValueDictionary<string, int>(collection = [], comparer = null).Comparer
    )

    let first = ReadOnlyValueDictionary<string, int>(dict [ "a", 1 ], ignoreCase)
    Assert.False(ValueDictionary<string, int>(source = first, comparer = null).ContainsKey "A")

[<Fact>]
let ``a sorted dictionary keeps its order through an explicit edit`` () =
    let source = ReadOnlySortedValueDictionary<string, int>(dict [ "b", 2; "a", 1 ], StringComparer.OrdinalIgnoreCase)

    let edits = SortedDictionary<string, int>(source, source.Comparer)
    edits["A"] <- 3
    let result = ReadOnlySortedValueDictionary<string, int>(edits, edits.Comparer)

    Assert.Equal<KeyValuePair<string, int>>([ KeyValuePair("a", 3); KeyValuePair("b", 2) ], result)
    Assert.Equal(1, source["a"])
