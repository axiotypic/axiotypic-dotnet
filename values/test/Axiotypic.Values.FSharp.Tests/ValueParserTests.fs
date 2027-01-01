// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.ValueParserTests

open System
open System.Globalization
open Axiotypic
open Axiotypic.Values
open Xunit

// Generic code can use the parser of any value type.
let private tryParseAny<'T when 'T: struct and 'T :> ValueType and 'T: (new: unit -> 'T) and 'T :> IParsable<'T>>
    (text: string)
    =
    match ValueParser.TryParse<'T>(text, CultureInfo.InvariantCulture) with
    | true, value -> ValueSome value
    | false, _ -> ValueNone

[<Fact>]
let ``Parse and TryParse use the parser of the type`` () =
    let text = " reader@example.org "
    let expected = EmailAddress.Parse("reader@example.org", CultureInfo.InvariantCulture)
    Assert.Equal(ValueSome expected, tryParseAny<EmailAddress> text)
    Assert.Equal(expected, ValueParser.Parse<EmailAddress>(text, CultureInfo.InvariantCulture))
    let ok, fromSpan = ValueParser.TryParse<EmailAddress>(text.AsSpan(), CultureInfo.InvariantCulture)
    Assert.True ok
    Assert.Equal(expected, fromSpan)
    Assert.Equal(expected, ValueParser.Parse<EmailAddress>(text.AsSpan(), CultureInfo.InvariantCulture))

[<Fact>]
let ``the parser for the underlying type reads strings and spans`` () =
    let text = "A label"
    let fromSpan, label =
        ValueParser.TryParseUnderlying<Label, CharSequence>(text.AsSpan(), CultureInfo.InvariantCulture)
    let fromString, sameLabel = ValueParser.TryParseUnderlying<Label, CharSequence>(text, CultureInfo.InvariantCulture)
    Assert.True(fromSpan)
    Assert.True(fromString)
    Assert.Equal<Label>(label, sameLabel)
    Assert.Same(text, sameLabel.ToString())

#nowarn "44" // The rest of the file is about the obsolete methods.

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
