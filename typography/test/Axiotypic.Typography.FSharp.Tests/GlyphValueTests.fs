// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Typography.FSharp.Tests.GlyphValueTests

open System
open System.Collections.Immutable
open System.Text.Json
open Axiotypic.Typography
open Axiotypic.Typography.Fonts
open Xunit

// A glyph that the caller moved. The library's own glyphs only come from layout.
[<Struct>]
type private PlacedGlyph = { Face: FontFace; Id: int; X: float; Y: float }

let private run =
    let line = TextLayout.SingleLine("A\u200BV", TextStyle(DejaVuSans.Regular, size = 2048.))
    Assert.Single line.Runs

[<Fact>]
let ``A hidden glyph can be kept and compared`` () =
    let glyph = run.Glyphs[1]

    Assert.True glyph.IsHidden
    Assert.Equal(0., glyph.Advance)
    Assert.True((glyph = run.Glyphs[1]))
    Assert.False((glyph = run.Glyphs[2]))

[<Fact>]
let ``Visible glyphs can be moved in a type of the caller`` () =
    // DejaVu Sans lacks the script capital N, so the line has glyphs from two faces.
    let style = TextStyle(DejaVuSans.Regular, size = 2048., FallbackFaces = ImmutableArray.Create NotoSansMath.Regular)

    let line = TextLayout.SingleLine("A\u200BV\U0001D4A9", style)

    let moved =
        [
            for run in line.Runs do
                for glyph in run.Glyphs do
                    if not glyph.IsHidden then
                        {
                            Face = run.Face
                            Id = glyph.GlyphId
                            X = glyph.OriginX + glyph.OffsetX + 10.
                            Y = glyph.OriginY + glyph.OffsetY
                        }
        ]

    Assert.Equal<PlacedGlyph list>(
        [
            { Face = DejaVuSans.Regular; Id = 36; X = 10.; Y = 0. }
            { Face = DejaVuSans.Regular; Id = 57; X = 1280.; Y = 0. }
            { Face = NotoSansMath.Regular; Id = 1347; X = 2681.; Y = 0. }
        ],
        moved
    )

[<Fact>]
let ``Reading a glyph or a segment from JSON fails`` () =
    // Deserialize can return null, and F# warns when that is asked of a struct. An array avoids the warning.
    let glyphs = JsonSerializer.Serialize [| run.Glyphs[2] |]
    let segments = JsonSerializer.Serialize [| DejaVuSans.Regular.GetOutline(50).Segments[1] |]

    Assert.Throws<NotSupportedException>(fun () -> JsonSerializer.Deserialize<PositionedGlyph[]> glyphs |> ignore)
    |> ignore

    Assert.Throws<NotSupportedException>(fun () -> JsonSerializer.Deserialize<OutlineSegment[]> segments |> ignore)
    |> ignore

[<Fact>]
let ``A curve can be read by name`` () =
    let curves =
        [
            for segment in DejaVuSans.Regular.GetOutline(50).Segments do
                match segment.Kind with
                | OutlineSegmentKind.Quadratic -> (segment.Control1X, segment.Control1Y), (segment.X, segment.Y)
                | _ -> ()
        ]

    // The first curve of the letter O.
    Assert.Equal(((587., 1356.), (457.5, 1192.)), List.head curves)

[<Fact>]
let ``The default values are visible glyph zero and a move to zero`` () =
    let glyph = Unchecked.defaultof<PositionedGlyph>
    let segment = Unchecked.defaultof<OutlineSegment>

    Assert.Equal((0, 0., false), (glyph.GlyphId, glyph.Advance, glyph.IsHidden))
    Assert.Equal((OutlineSegmentKind.Move, 0., 0.), (segment.Kind, segment.X, segment.Y))
