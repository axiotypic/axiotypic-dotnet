// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Typography.FSharp.Tests.TextStyleTests

open System
open System.Collections.Immutable
open System.IO
open Axiotypic.Typography
open Xunit

let private load () =
    use stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fonts", "NotoSans-Regular.ttf"))

    FontFace.Load stream

[<Fact>]
let ``A style takes a language and features`` () =
    let face = load ()

    let style =
        TextStyle(
            face,
            size = 16.,
            Language = "sr",
            Features = ImmutableArray.Create(FontFeature "tnum", FontFeature("liga", 0))
        )

    match style.Language with
    | null -> failwith "The style lost its language."
    | language -> Assert.Equal("sr", language)

    Assert.Equal<FontFeature>([ FontFeature("tnum", 1); FontFeature("liga", 0) ], style.Features)

[<Fact>]
let ``Features that contradict each other are refused`` () =
    let face = load ()

    Assert.Throws<ArgumentException>(
        "value",
        fun () ->
            TextStyle(face, size = 16., Features = ImmutableArray.Create(FontFeature "tnum", FontFeature "pnum"))
            |> ignore
    )
    |> ignore

[<Fact>]
let ``A named feature equals its tag and value`` () =
    let pairs =
        [
            FontFeature.TabularFigures, FontFeature "tnum"
            FontFeature.ProportionalFigures, FontFeature "pnum"
            FontFeature.LiningFigures, FontFeature "lnum"
            FontFeature.OldStyleFigures, FontFeature "onum"
            FontFeature.SlashedZero, FontFeature "zero"
            FontFeature.SmallCapitals, FontFeature "smcp"
            FontFeature.Kerning true, FontFeature("kern", 1)
            FontFeature.Kerning false, FontFeature("kern", 0)
            FontFeature.StandardLigatures true, FontFeature("liga", 1)
            FontFeature.StandardLigatures false, FontFeature("liga", 0)
        ]

    for named, raw in pairs do
        Assert.Equal(raw, named)

[<Fact>]
let ``A style takes named features`` () =
    let style =
        TextStyle(
            load (),
            size = 1000.,
            Features = ImmutableArray.Create(FontFeature.TabularFigures, FontFeature.StandardLigatures false)
        )

    Assert.Equal<FontFeature>([ FontFeature "tnum"; FontFeature("liga", 0) ], style.Features)

    // FontFeatureTests.cs has the same advances, and names their source.
    Assert.Equal(4. * 572., TextLayout.SingleLine("0105", style).Advance)
    Assert.Equal(605. + 344. + 344. + 258. + 480. + 564., TextLayout.SingleLine("office", style).Advance)

[<Fact>]
let ``Named features that contradict each other are refused`` () =
    let face = load ()

    for first, second in
        [
            FontFeature.TabularFigures, FontFeature.ProportionalFigures
            FontFeature.LiningFigures, FontFeature.OldStyleFigures
            FontFeature.Kerning true, FontFeature.Kerning false
        ] do
        Assert.Throws<ArgumentException>(
            "value",
            fun () -> TextStyle(face, size = 16., Features = ImmutableArray.Create(first, second)) |> ignore
        )
        |> ignore

[<Fact>]
let ``A style takes either choice for unsupported text`` () =
    let face = load ()

    Assert.Equal(UnsupportedTextHandling.Reject, TextStyle(face, size = 16.).UnsupportedTextHandling)

    for choice in [ UnsupportedTextHandling.Reject; UnsupportedTextHandling.Replace ] do
        Assert.Equal(choice, TextStyle(face, size = 16., UnsupportedTextHandling = choice).UnsupportedTextHandling)

[<Theory>]
[<InlineData(-1)>]
[<InlineData(42)>]
let ``Another number is not a choice for unsupported text`` (number: int) =
    let face = load ()
    let choice = enum<UnsupportedTextHandling> number

    let error =
        Assert.Throws<ArgumentOutOfRangeException>(
            "value",
            fun () -> TextStyle(face, size = 16., UnsupportedTextHandling = choice) |> ignore
        )

    Assert.Equal(box choice, error.ActualValue)

[<Fact>]
let ``Another size keeps the other settings`` () =
    let style =
        TextStyle(
            load (),
            size = 16.,
            FallbackFaces = ImmutableArray.Create(load ()),
            Language = "sr",
            Features = ImmutableArray.Create(FontFeature "tnum"),
            UnsupportedTextHandling = UnsupportedTextHandling.Replace
        )

    let caption = style.WithSize(style.Size * 0.5)

    Assert.Equal(16., style.Size)
    Assert.Equal(8., caption.Size)
    Assert.Same(style.Face, caption.Face)
    Assert.Equal<FontFace>(style.FallbackFaces, caption.FallbackFaces)
    Assert.Equal(style.Language, caption.Language)
    Assert.Equal<FontFeature>(style.Features, caption.Features)
    Assert.Equal(style.UnsupportedTextHandling, caption.UnsupportedTextHandling)
    Assert.Same(style, style.WithSize 16.)

[<Theory>]
[<InlineData(0.)>]
[<InlineData(-1.)>]
[<InlineData(Double.NaN)>]
[<InlineData(Double.PositiveInfinity)>]
let ``Another size is positive and finite`` (size: float) =
    let style = TextStyle(load (), size = 16.)

    Assert.Throws<ArgumentOutOfRangeException>("size", (fun () -> style.WithSize size |> ignore)) |> ignore
