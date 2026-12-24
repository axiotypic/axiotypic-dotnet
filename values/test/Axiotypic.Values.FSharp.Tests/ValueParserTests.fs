// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.ValueParserTests

open System
open System.Globalization
open Axiotypic
open Axiotypic.Values
open Xunit

// The arguments have no type annotations, so these fail to compile if an overload makes the calls ambiguous.
let private tryParse s = ValueParser.TryParse<Label, CharSequence>(s, CultureInfo.InvariantCulture)

let private tryParseString s = ValueParser.TryParseString<Label, CharSequence>(s, CultureInfo.InvariantCulture)

[<Fact>]
let ``a parser for spans and one for strings need no type annotations`` () =
    let text = "A label"
    let fromSpan, label = tryParse (text.AsSpan())
    let fromString, sameLabel = tryParseString text
    Assert.True(fromSpan)
    Assert.True(fromString)
    Assert.Equal<Label>(label, sameLabel)
    Assert.Same(text, sameLabel.ToString())
