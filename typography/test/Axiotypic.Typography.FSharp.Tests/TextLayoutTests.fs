// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Typography.FSharp.Tests.TextLayoutTests

open System
open System.IO
open System.Threading
open Axiotypic.Typography
open Axiotypic.Typography.Fonts
open Xunit

let private noto =
    use stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts", "NotoSans-Regular.ttf"))

    FontFace.Load stream

// The glyph, its range and its advance. At a size equal to the units per em, lengths are whole font units.
let private glyphs (line: TextLine) =
    [
        for run in line.Runs do
            for glyph, range in Seq.zip run.Glyphs run.TextRanges do
                glyph.GlyphId, (range.Start, range.Length), glyph.Advance
    ]

[<Fact>]
let ``AV office has the glyphs, ranges and advances that C# gets`` () =
    // TextLayoutTests.cs has the same values, and names their source.
    let inNoto = TextLayout.SingleLine("AV office", TextStyle(noto, size = 1000.))
    let inDejaVu = TextLayout.SingleLine("AV office", TextStyle(DejaVuSans.Regular, size = 2048.))

    Assert.Equal<(int * (int * int) * float) list>(
        [
            36, (0, 1), 599.
            57, (1, 1), 600.
            3, (2, 1), 260.
            82, (3, 1), 605.
            1654, (4, 3), 946.
            70, (7, 1), 480.
            72, (8, 1), 564.
        ],
        glyphs inNoto
    )

    Assert.Equal<(int * (int * int) * float) list>(
        [
            36, (0, 1), 1270.
            57, (1, 1), 1401.
            3, (2, 1), 651.
            82, (3, 1), 1253.
            5041, (4, 3), 1980.
            70, (7, 1), 1126.
            72, (8, 1), 1260.
        ],
        glyphs inDejaVu
    )

    Assert.Equal(4054., inNoto.Advance)
    Assert.Equal(8941., inDejaVu.Advance)
    Assert.Equal(Some(TextBounds(0., -765., 4003., 10.)), Option.ofNullable inNoto.InkBounds)

[<Fact>]
let ``A line of spaces has an advance and no ink`` () =
    let line = TextLayout.SingleLine("  ", TextStyle(noto, size = 1000.))

    Assert.Equal(520., line.Advance)
    Assert.Equal(None, Option.ofNullable line.InkBounds)

[<Fact>]
let ``The result of a try can be read by pattern`` () =
    let describe (text: string) unsupported =
        match TextLayout.TrySingleLine(text, TextStyle(noto, size = 1000., UnsupportedText = unsupported)) with
        | true, NonNull line, diagnostics -> $"{line.Advance} with {diagnostics.Length} replaced"
        | _, _, diagnostics ->
            String.concat
                ", "
                [
                    for diagnostic in diagnostics do
                        match diagnostic.Code, diagnostic.Script with
                        | TextDiagnosticCode.UnsupportedScript, NonNull script ->
                            $"{script} at {diagnostic.Start}, length {diagnostic.Length}, faces {diagnostic.Faces.Length}"
                        | code, _ -> $"{code} at {diagnostic.Start}, length {diagnostic.Length}"
                ]

    Assert.Equal("4054 with 0 replaced", describe "AV office" UnsupportedText.Reject)
    Assert.Equal("Hebr at 2, length 2, faces 1", describe "a \u05D0\u05D1" UnsupportedText.Reject)
    Assert.Equal("LineBreak at 1, length 1", describe "a\nb" UnsupportedText.Reject)
    Assert.Equal("1889 with 1 replaced", describe "A\U0001F600B" UnsupportedText.Replace)

[<Fact>]
let ``A try with a token gives the same pattern`` () =
    use source = new CancellationTokenSource()
    let style = TextStyle(noto, size = 1000.)

    let describe text =
        match TextLayout.TrySingleLine(text, style, source.Token) with
        | true, NonNull line, diagnostics -> $"{line.Advance} with {diagnostics.Length} replaced"
        | _, _, diagnostics -> $"{(Assert.Single diagnostics).Code}"

    Assert.Equal("4054 with 0 replaced", describe "AV office")
    Assert.Equal("LineBreak", describe "a\nb")

    source.Cancel()

    let error = Assert.Throws<OperationCanceledException>(fun () -> describe "AV office" |> ignore)

    Assert.Equal(source.Token, error.CancellationToken)

    // The style is still usable, and the call without a token means what it did.
    match TextLayout.TrySingleLine("AV office", style) with
    | true, NonNull line, _ -> Assert.Equal(4054., line.Advance)
    | _ -> failwith "The line was not set."

[<Fact>]
let ``A line that cannot be set throws with its diagnostics`` () =
    let error =
        Assert.Throws<TypographyException>(fun () ->
            TextLayout.SingleLine("\u0633\u0644", TextStyle(noto, size = 12.)) |> ignore)

    let diagnostic = Assert.Single error.Diagnostics
    Assert.Equal(TextDiagnosticCode.UnsupportedScript, diagnostic.Code)
    Assert.Equal(Some(TextRange(0, 2)), Option.ofNullable diagnostic.Range)
    Assert.Equal((0, 2), (diagnostic.Start, diagnostic.Length))
    Assert.Equal("Arab", diagnostic.Script)
    Assert.Same(noto, Assert.Single diagnostic.Faces)

[<Fact>]
let ``Diagnostic Range distinguishes location-free font errors from empty input`` () =
    use invalid = new MemoryStream([| 1uy; 2uy; 3uy; 4uy |])
    let loadError = Assert.Throws<TypographyException>(fun () -> FontFace.Load invalid |> ignore)
    let fontDiagnostic = Assert.Single loadError.Diagnostics
    Assert.Equal(TextDiagnosticCode.UnsupportedFont, fontDiagnostic.Code)
    Assert.Equal(None, Option.ofNullable fontDiagnostic.Range)
    Assert.Equal((0, 0), (fontDiagnostic.Start, fontDiagnostic.Length))

    let _, _, diagnostics = TextLayout.TrySingleLine("", TextStyle(noto, size = 12., Language = "zz"))

    let emptyDiagnostic = Assert.Single diagnostics
    Assert.Equal(TextDiagnosticCode.UnsupportedLanguage, emptyDiagnostic.Code)
    Assert.Equal(Some(TextRange(0, 0)), Option.ofNullable emptyDiagnostic.Range)
    Assert.Equal(0, emptyDiagnostic.Range.Value.End)
    Assert.Equal((0, 0), (emptyDiagnostic.Start, emptyDiagnostic.Length))

[<Fact>]
let ``TextRange End slices supplementary scalars, ligatures and combining marks`` () =
    let slice (text: string) (range: TextRange) = text.AsSpan(range.Start, range.End - range.Start).ToString()

    let supplementaryStyle =
        TextStyle(
            DejaVuSans.Regular,
            size = 16.,
            FallbackFaces = System.Collections.Immutable.ImmutableArray.Create NotoSansMath.Regular
        )

    let supplementary = TextLayout.SingleLine("a\U0001D4A9b", supplementaryStyle)

    let supplementarySlices =
        [
            for run in supplementary.Runs do
                for range in run.TextRanges do
                    (range.Start, range.End), slice supplementary.Text range
        ]

    Assert.Equal<((int * int) * string) list>([ (0, 1), "a"; (1, 3), "\U0001D4A9"; (3, 4), "b" ], supplementarySlices)

    let ligature = TextLayout.SingleLine("AV office", TextStyle(noto, size = 16.))
    let ligatureRange = ligature.Runs.[0].TextRanges.[4]
    Assert.Equal((4, 3, 7), (ligatureRange.Start, ligatureRange.Length, ligatureRange.End))
    Assert.Equal("ffi", slice ligature.Text ligatureRange)

    let combining = TextLayout.SingleLine("Wg\u0316", TextStyle(DejaVuSans.Regular, size = 16.))

    let combiningSlices =
        [
            for run in combining.Runs do
                for range in run.TextRanges do
                    (range.Start, range.End), slice combining.Text range
        ]

    Assert.Equal<((int * int) * string) list>([ (0, 1), "W"; (1, 3), "g\u0316"; (1, 3), "g\u0316" ], combiningSlices)

[<Fact>]
let ``TextRange End checks overflow without affecting equality or formatting`` () =
    let high = TextRange(Int32.MaxValue, 1)
    let low = TextRange(Int32.MinValue, -1)

    Assert.Throws<OverflowException>(fun () -> high.End |> ignore) |> ignore
    Assert.Throws<OverflowException>(fun () -> low.End |> ignore) |> ignore

    Assert.Equal(TextRange(Int32.MaxValue, 1), high)
    Assert.Equal(TextRange(Int32.MinValue, -1), low)
    Assert.True((high = TextRange(Int32.MaxValue, 1)))
    Assert.True((low = TextRange(Int32.MinValue, -1)))
    Assert.Equal(high.GetHashCode(), TextRange(Int32.MaxValue, 1).GetHashCode())

    let culture = System.Globalization.CultureInfo.CurrentCulture
    Assert.Equal($"TextRange {{ Start = {Int32.MaxValue.ToString culture}, Length = 1 }}", high.ToString())
    Assert.Equal(
        $"TextRange {{ Start = {Int32.MinValue.ToString culture}, Length = {(-1).ToString culture} }}",
        low.ToString()
    )

    let start, length = high.Deconstruct()
    Assert.Equal((Int32.MaxValue, 1), (start, length))
