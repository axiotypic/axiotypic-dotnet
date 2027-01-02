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
    Assert.Equal((0, 2), (diagnostic.Start, diagnostic.Length))
    Assert.Equal("Arab", diagnostic.Script)
    Assert.Same(noto, Assert.Single diagnostic.Faces)
    Assert.Null diagnostic.Feature
    Assert.False diagnostic.FeatureReason.HasValue
    Assert.Null diagnostic.Face

[<Fact>]
let ``Feature diagnostics name the request, reason and selected face without parsing the message`` () =
    let check text (style: TextStyle) =
        match TextLayout.TrySingleLine(text, style) with
        | false, null, diagnostics ->
            [
                for diagnostic in diagnostics do
                    diagnostic.Code,
                    Option.ofObj diagnostic.Feature,
                    Option.ofNullable diagnostic.FeatureReason,
                    Option.ofObj diagnostic.Face,
                    diagnostic.Faces.Length,
                    (diagnostic.Start, diagnostic.Length),
                    Option.ofObj diagnostic.Script
            ]
        | _ -> failwith "Expected layout to fail."

    let styleWith (features: FontFeature array) =
        TextStyle(
            DejaVuSans.Regular,
            size = 16.,
            Features = System.Collections.Immutable.ImmutableArray.CreateRange features
        )

    Assert.Equal(
        [
            TextDiagnosticCode.UnsupportedFeature,
            Some(FontFeature "salt"),
            Some UnsupportedFeatureReason.UnsupportedTag,
            None,
            0,
            (0, 1),
            None
        ],
        check "1" (styleWith [| FontFeature "salt" |])
    )

    Assert.Equal(
        [
            TextDiagnosticCode.UnsupportedFeature,
            Some(FontFeature("tnum", 2)),
            Some UnsupportedFeatureReason.UnsupportedValue,
            None,
            0,
            (0, 1),
            None
        ],
        check "1" (styleWith [| FontFeature("tnum", 2) |])
    )

    Assert.Equal(
        [
            TextDiagnosticCode.UnsupportedFeature,
            Some FontFeature.TabularFigures,
            Some UnsupportedFeatureReason.MissingFromFont,
            Some DejaVuSans.Regular,
            0,
            (0, 1),
            Some "Zyyy"
        ],
        check "1" (styleWith [| FontFeature.TabularFigures |])
    )

    // Several simultaneous requests before font selection and on a fallback run.
    Assert.Equal(
        [
            TextDiagnosticCode.UnsupportedFeature,
            Some(FontFeature "salt"),
            Some UnsupportedFeatureReason.UnsupportedTag,
            None,
            0,
            (0, 1),
            None
            TextDiagnosticCode.UnsupportedFeature,
            Some(FontFeature("tnum", 2)),
            Some UnsupportedFeatureReason.UnsupportedValue,
            None,
            0,
            (0, 1),
            None
        ],
        check "1" (styleWith [| FontFeature "salt"; FontFeature("tnum", 2) |])
    )

    let fallbackStyle =
        TextStyle(
            noto,
            size = 16.,
            FallbackFaces = System.Collections.Immutable.ImmutableArray.Create DejaVuSans.Regular,
            Features =
                System.Collections.Immutable.ImmutableArray.Create(FontFeature.TabularFigures, FontFeature.SlashedZero)
        )

    Assert.Equal(
        [
            TextDiagnosticCode.UnsupportedFeature,
            Some FontFeature.TabularFigures,
            Some UnsupportedFeatureReason.MissingFromFont,
            Some DejaVuSans.Regular,
            0,
            (2, 1),
            Some "Latn"
            TextDiagnosticCode.UnsupportedFeature,
            Some FontFeature.SlashedZero,
            Some UnsupportedFeatureReason.MissingFromFont,
            Some DejaVuSans.Regular,
            0,
            (2, 1),
            Some "Latn"
        ],
        check "ab\u2192" fallbackStyle
    )

    // Disabling an absent supported feature stays valid across faces.
    let disabledStyle =
        TextStyle(
            noto,
            size = 16.,
            FallbackFaces = System.Collections.Immutable.ImmutableArray.Create DejaVuSans.Regular,
            Features =
                System.Collections.Immutable.ImmutableArray.Create(
                    FontFeature("tnum", 0),
                    FontFeature.StandardLigatures false
                )
        )

    match TextLayout.TrySingleLine("ab\u2192", disabledStyle) with
    | true, NonNull line, diagnostics ->
        Assert.Equal(2, line.Runs.Length)
        Assert.Empty diagnostics
    | _ -> failwith "Expected layout to succeed when absent supported features are turned off."
