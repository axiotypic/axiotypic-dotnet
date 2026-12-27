// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.GeneratedValueTests

open System
open System.Text.Json
open Axiotypic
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
