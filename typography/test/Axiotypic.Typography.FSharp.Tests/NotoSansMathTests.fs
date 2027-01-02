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

    let line = TextLayout.CreateLine("𝒩(μ, σ²)", style)

    Assert.Same(NotoSansMath.Regular, line.Runs[0].Face)
    Assert.Empty(line.Diagnostics)

[<Fact>]
let ``Another size scales the text of both faces`` () =
    let style = TextStyle(DejaVuSans.Regular, size = 12., FallbackFaces = [| NotoSansMath.Regular |].ToImmutableArray())
    let line = TextLayout.CreateLine("𝒩(μ, σ²)", style)

    let larger = TextLayout.CreateLine("𝒩(μ, σ²)", style.WithSize 24.)

    Assert.Equal<FontFace>([ NotoSansMath.Regular; DejaVuSans.Regular ], larger.Runs |> Seq.map _.Face)
    Assert.All(larger.Runs, (fun run -> Assert.Equal(24., run.Size)))
    Assert.Equal(2. * line.Advance, larger.Advance)
    Assert.Equal(line.Advance, TextLayout.CreateLine("𝒩(μ, σ²)", style).Advance)
