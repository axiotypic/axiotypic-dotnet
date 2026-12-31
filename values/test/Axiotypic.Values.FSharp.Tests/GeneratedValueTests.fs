// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.GeneratedValueTests

open System
open System.Collections.Generic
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
