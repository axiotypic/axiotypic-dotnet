// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.TextOverloadTests

open System
open System.Globalization
open Axiotypic.Values
open Axiotypic.Values.Units
open Axiotypic.Values.TestValues
open Xunit

let private invariant = CultureInfo.InvariantCulture

let private parseAny<'T when 'T :> IParsable<'T>> (text: string) = 'T.Parse(text, invariant)

let private parseAnySpan<'T when 'T :> ISpanParsable<'T>> (text: string) =
    let span = text.AsSpan()
    'T.Parse(span, invariant)

let private formatAny (value: #ISpanFormattable) = value.ToString(null, invariant)

[<Fact>]
let ``strings and spans give the same quantity`` () =
    let expected = Length.FromMillimeters 2.5
    let text = "2.5 mm"
    Assert.Equal(expected, Length.Parse(text, invariant))
    Assert.Equal(expected, Length.Parse(s = text, provider = invariant))
    Assert.Equal(expected, Length.Parse(text.AsSpan(), invariant))
    Assert.Equal(expected, parseAny<Length> text)
    Assert.Equal(expected, parseAnySpan<Length> text)
    Assert.Equal((true, expected), Length.TryParse(text, invariant))

    match Length.TryParse(text.AsSpan(), invariant) with
    | true, value -> Assert.Equal(expected, value)
    | false, _ -> Assert.Fail "The span was refused."

    Assert.Equal(Mass.FromGrams 2.5, parseAnySpan<Mass> "2.5g")
    Assert.Equal(Volume.FromLiters 2.5, parseAnySpan<Volume> "2.5 L")
    Assert.Equal("mg/dL", (parseAnySpan<UnitCode> "mg/dL").Text)

[<Fact>]
let ``calls without a provider compile for strings and spans`` () =
    let text = "25 mm"
    Assert.Equal(Length.FromMillimeters 25.0, Length.Parse text)
    Assert.Equal(Length.FromMillimeters 25.0, Length.Parse(text.AsSpan()))
    Assert.Equal((true, Length.FromMillimeters 25.0), Length.TryParse text)
    Assert.Equal((true, Length.FromMillimeters 25.0), Length.TryParse(text.AsSpan()))

    // A function needs the type of its parameter to choose between the string and the span.
    let parseTag (value: string) = Tag.Parse value
    Assert.Equal<Tag list>([ Tag.Parse "abc"; Tag.Parse("def".AsSpan()) ], [ "abc"; "def" ] |> List.map parseTag)
    Assert.Equal<Tag list>([ Tag.Parse "abc" ], [ "abc" ] |> List.map Tag.Parse)
    Assert.Equal(Code.Parse "A1", Code.Parse("A1".AsSpan()))
    Assert.Equal(YearDate.Parse "2026", YearDate.Parse("2026".AsSpan()))
    Assert.Equal(DateMonthOnly.Parse "2026-03", snd (DateMonthOnly.TryParse "2026-03"))

    // The generator writes every overload of this type.
    Assert.Equal(AddableInt32Value.Parse "25", AddableInt32Value.Parse("25".AsSpan()))

[<Fact>]
let ``null is refused`` () =
    Assert.False(fst (Length.TryParse(null: string | null)))
    Assert.False(fst (UnitCode.TryParse((null: string | null), invariant)))
    Assert.False(fst (Tag.TryParse(null: string | null)))

    Assert.Throws<ArgumentNullException>("s", fun () -> Mass.Parse(Unchecked.defaultof<string>, invariant) |> ignore)
    |> ignore

    Assert.Throws<FormatException>(fun () -> Volume.Parse("2.5", invariant) |> ignore) |> ignore

[<Fact>]
let ``quantities are written to spans and strings`` () =
    let volume = Volume.FromLiters 2.5
    let buffer = Array.zeroCreate<char> 8
    let mutable written = 0
    Assert.True(volume.TryFormat(buffer.AsSpan(), &written, "F2".AsSpan(), invariant))
    Assert.Equal(6, written)
    Assert.Equal("2.50 L", String(buffer, 0, 6))
    Assert.False(volume.TryFormat(buffer.AsSpan(0, 5), &written, "F2".AsSpan(), invariant))
    Assert.Equal(0, written)
    Assert.Equal((true, 5), UnitCode.Parse("mg/dL").TryFormat(buffer.AsSpan()))
    Assert.Equal("2.5 L", volume.ToString invariant)
    Assert.Equal("2.50 L", volume.ToString("F2", invariant))
    Assert.Equal("2.5 L", formatAny volume)
    Assert.Equal("2500 mL", volume.ToString(null, invariant, UnitOfVolume.Milliliter))
