// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Typography.FSharp.Tests.NotoSansMathTests

open System.Collections.Immutable
open Axiotypic.Typography
open Axiotypic.Typography.Fonts
open Xunit

[<Fact>]
let ``A second face supplies a symbol that the first one lacks`` () =
    let style = TextStyle(DejaVuSans.Regular, size = 12., FallbackFaces = [| NotoSansMath.Regular |].ToImmutableArray())

    let line = TextLayout.SingleLine("𝒩(μ, σ²)", style)

    Assert.Same(NotoSansMath.Regular, line.Runs[0].Face)
    Assert.Empty(line.Diagnostics)
