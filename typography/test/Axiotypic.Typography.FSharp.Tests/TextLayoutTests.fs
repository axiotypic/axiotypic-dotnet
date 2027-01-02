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
let ``A warning can be told from the error that stops a line`` () =
    let severities unsupported =
        let style = TextStyle(noto, size = 12., UnsupportedText = unsupported)
        let isSet, _, diagnostics = TextLayout.TrySingleLine("A\uFE0F\t", style)

        isSet,
        [
            for diagnostic in diagnostics do
                match diagnostic.Severity with
                | TextDiagnosticSeverity.Warning -> $"warning {diagnostic.Code}"
                | TextDiagnosticSeverity.Error -> $"error {diagnostic.Code}"
                | other -> failwith $"Unknown severity {other}."
        ]

    Assert.Equal(
        (false, [ "warning UnsupportedPresentation"; "error MissingGlyph" ]),
        severities UnsupportedText.Reject
    )
    Assert.Equal(
        (true, [ "warning UnsupportedPresentation"; "warning MissingGlyph" ]),
        severities UnsupportedText.Replace
    )

    let error =
        Assert.Throws<TypographyException>(fun () ->
            TextLayout.SingleLine("A\uFE0F\t", TextStyle(noto, size = 12.)) |> ignore)

    Assert.Equal(TextDiagnosticCode.MissingGlyph, error.PrimaryDiagnostic.Code)
    Assert.Same(error.Diagnostics[1], error.PrimaryDiagnostic)
    Assert.Equal(error.PrimaryDiagnostic.Message, error.Message)

[<Fact>]
let ``A line that cannot be set throws with its diagnostics`` () =
    let error =
        Assert.Throws<TypographyException>(fun () ->
            TextLayout.SingleLine("\u0633\u0644", TextStyle(noto, size = 12.)) |> ignore)

    let diagnostic = Assert.Single error.Diagnostics
    Assert.Equal(TextDiagnosticCode.UnsupportedScript, diagnostic.Code)
    Assert.Equal((0, 2), (diagnostic.Start, diagnostic.Length))
    Assert.Equal("Arab", diagnostic.Script)
    Assert.Same(noto, Assert.Single diagnostic.Faces)
