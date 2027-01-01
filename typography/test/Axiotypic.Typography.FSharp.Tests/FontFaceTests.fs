// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Typography.FSharp.Tests.FontFaceTests

open System
open System.IO
open System.Text
open Axiotypic.Typography
open Axiotypic.Typography.Fonts
open Xunit

let private load () =
    use stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts", "NotoSans-Regular.ttf"))

    FontFace.Load stream

[<Fact>]
let ``An outline can be read by pattern`` () =
    let face = load ()

    let steps =
        [
            for segment in face.GetOutline(0).Segments do
                match segment.Kind with
                | OutlineSegmentKind.Move -> $"M{segment.X},{segment.Y}"
                | OutlineSegmentKind.Line -> $"L{segment.X},{segment.Y}"
                | OutlineSegmentKind.Close -> "Z"
                | kind -> failwith $"The missing-glyph box has no {kind}."
        ]

    Assert.Equal(1000, face.UnitsPerEm)
    Assert.Equal("M94,0 L94,714 L505,714 L505,0 Z M145,51 L454,51 L454,663 L145,663 Z", String.concat " " steps)

[<Fact>]
let ``A glyph can be found by pattern`` () =
    let find (face: FontFace) scalar =
        match face.TryGetGlyphId scalar with
        | true, glyphId when glyphId < face.GlyphCount -> Some glyphId
        | true, glyphId -> failwith $"The font has no glyph {glyphId}."
        | false, _ -> None

    // The fontTools library read these numbers from the files. U+1D4A9 is a script capital N.
    Assert.Equal(Some 36, find DejaVuSans.Regular (Rune 'A'))
    Assert.Equal(Some 1347, find NotoSansMath.Regular (Rune 0x1D4A9))
    Assert.Equal(None, find DejaVuSans.Regular (Rune 0x1D4A9))

[<Fact>]
let ``A glyph can be found with a mutable value`` () =
    let mutable glyphId = -1

    Assert.True(NotoSansMath.Regular.TryGetGlyphId(Rune 0x1D4A9, &glyphId))
    Assert.Equal(1347, glyphId)

    Assert.False(DejaVuSans.Regular.TryGetGlyphId(Rune 0x1D4A9, &glyphId))
    Assert.Equal(0, glyphId)

[<Fact>]
let ``A diagnostic can be read by pattern`` () =
    use stream = new MemoryStream("OTTO and more"B)

    let code =
        try
            FontFace.Load stream |> ignore
            None
        with :? TypographyException as error ->
            Some error.Diagnostics[0].Code

    match code with
    | Some TextDiagnosticCode.UnsupportedFont -> ()
    | other -> failwith $"Expected an unsupported font and got {other}."

[<Fact>]
let ``A closed stream is refused as unreadable`` () =
    let stream = new MemoryStream("a font"B)
    stream.Dispose()

    let error = Assert.Throws<ArgumentException>("stream", fun () -> FontFace.Load stream |> ignore)

    Assert.Contains("cannot be read", error.Message)
