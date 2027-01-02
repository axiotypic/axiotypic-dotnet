// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.GeneratedValueTests

open System
open System.Collections.Generic
open System.Globalization
open System.Numerics
open System.Text.Json
open Axiotypic
open Axiotypic.Values
open Axiotypic.Values.TestValues
open Xunit

[<Fact>]
let ``guarded reads return the same code as either conversion`` () =
    let code = GuardedCode.ParseInvariant("usd")
    let ok, raw = code.TryGetValue()
    Assert.True(ok)
    Assert.Equal<AsciiChar3>(GuardedCode.op_Implicit code, raw)

    let other = ExplicitCode.ParseInvariant("usd")
    let found, value = other.TryGetValue()
    Assert.True(found)
    Assert.Equal<AsciiChar3>(ExplicitCode.op_Explicit other, value)

    let missing, empty = Unchecked.defaultof<GuardedCode>.TryGetValue()
    Assert.False(missing)
    Assert.Equal<AsciiChar3>(Unchecked.defaultof<_>, empty)

    let valid, invalid = ExplicitCode.TryParseInvariant("ZZZ")
    Assert.False(valid)
    Assert.False(fst (invalid.TryGetValue()))
    Assert.Throws<InvalidOperationException>(fun () -> JsonSerializer.Serialize(invalid) |> ignore) |> ignore

[<Fact>]
let ``a custom formatter writes the default from F#`` () =
    let text = "<uninitialized>"
    let id = Unchecked.defaultof<DiagnosticId>
    let buffer = Array.zeroCreate<char> text.Length

    let ok, written = id.TryFormat(buffer.AsSpan())
    Assert.True(ok)
    Assert.Equal(text, String(buffer, 0, written))

    let short, none = id.TryFormatInvariant(buffer.AsSpan(1))
    Assert.False(short)
    Assert.Equal(0, none)

let inline private add<'T when 'T :> IAdditionOperators<'T, 'T, 'T>> (left: 'T) (right: 'T) = left + right

let inline private negate<'T when 'T :> INegatableValue<'T>> (value: 'T) = -value

[<Fact>]
let ``addition works for either sign and negation works for a signed change`` () =
    let five = AddableInt32Value.FromValue(5)
    Assert.Equal<AddableInt32Value>(AddableInt32Value.FromValue(-5), negate five)
    Assert.Equal<AddableInt32Value>(AddableInt32Value.FromValue(0), add five (negate five))
    Assert.Equal<UInt16Value>(UInt16Value.FromValue(7us), add (UInt16Value.FromValue(5us)) (UInt16Value.FromValue(2us)))

let private parse<'T when 'T :> IParsable<'T>> (text: string) = 'T.Parse(text, CultureInfo.InvariantCulture)

let private format<'T when 'T :> IFormattable> (value: 'T) = value.ToString(null, CultureInfo.InvariantCulture)

let private areEqual<'T when 'T :> IEquatable<'T>> (left: 'T) (right: 'T) = left.Equals right

[<Fact>]
let ``generic code can require one capability of a wrapper`` () =
    Assert.Equal("-7", format (parse<AddableInt32Value> "-7"))
    Assert.Equal("USD", format (parse<GuardedCode> "usd"))
    Assert.Throws<FormatException>(fun () -> parse<UInt16Value> "-7" |> ignore) |> ignore
    Assert.True(areEqual (parse<UInt16Value> "7") (UInt16Value.FromValue 7us))
    Assert.False(areEqual (parse<AddableInt32Value> "7") (AddableInt32Value.FromValue -7))

[<Fact>]
let ``a sum is checked and keeps the type of the wrapper`` () =
    let signed = [ AddableInt32Value.FromValue 5; AddableInt32Value.FromValue -7 ]
    Assert.Equal<AddableInt32Value>(
        AddableInt32Value.FromValue -2,
        ValueCollectionExtensions.Sum<AddableInt32Value, int> signed
    )

    let unsigned = [| UInt16Value.FromValue UInt16.MaxValue; UInt16Value.FromValue 1us |]
    Assert.Throws<OverflowException>(fun () -> unsigned.Sum<UInt16Value, uint16>() |> ignore) |> ignore

[<Fact>]
let ``a wrapper around a number is a JSON dictionary key`` () =
    let counts = Dictionary<AgreementLevel, int>()
    counts[AgreementLevel.Agree] <- 1
    counts[AgreementLevel.DisagreeStrongly] <- 2

    let json = JsonSerializer.Serialize counts
    Assert.Equal("""{"1":1,"-2":2}""", json)

    let read = nonNull (JsonSerializer.Deserialize<Dictionary<AgreementLevel, int>> json)
    Assert.Equal(1, read[AgreementLevel.Agree])
    Assert.Equal(2, read[AgreementLevel.DisagreeStrongly])

[<Fact>]
let ``a zero that its type rejects is not written as a value or a key`` () =
    let unset = Unchecked.defaultof<PositiveCount>
    let counts = Dictionary<PositiveCount, int>()
    counts[unset] <- 1

    Assert.Throws<InvalidOperationException>(fun () -> JsonSerializer.Serialize unset |> ignore) |> ignore
    Assert.Throws<InvalidOperationException>(fun () -> JsonSerializer.Serialize counts |> ignore) |> ignore

[<Fact>]
let ``a date has the same text in every culture unless a format is given`` () =
    let thai = CultureInfo.GetCultureInfo "th-TH"
    let date = ShipDate.FromValue(DateOnly(2026, 12, 31))

    Assert.Equal("2026-12-31", date.ToString())
    Assert.Equal("2026-12-31", date.ToString(null, thai))
    Assert.Equal("31/12/2569", date.ToString("dd/MM/yyyy", thai))
    Assert.Equal(date, ShipDate.Parse("2026-12-31", thai))
    Assert.Equal("\"2026-12-31\"", JsonSerializer.Serialize date)
