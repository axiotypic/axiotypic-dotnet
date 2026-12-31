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
let ``A style takes either choice for unsupported text`` () =
    let face = load ()

    Assert.Equal(UnsupportedText.Reject, TextStyle(face, size = 16.).UnsupportedText)

    for choice in [ UnsupportedText.Reject; UnsupportedText.Replace ] do
        Assert.Equal(choice, TextStyle(face, size = 16., UnsupportedText = choice).UnsupportedText)

[<Theory>]
[<InlineData(-1)>]
[<InlineData(42)>]
let ``Another number is not a choice for unsupported text`` (number: int) =
    let face = load ()
    let choice = enum<UnsupportedText> number

    let error =
        Assert.Throws<ArgumentOutOfRangeException>(
            "value",
            fun () -> TextStyle(face, size = 16., UnsupportedText = choice) |> ignore
        )

    Assert.Equal(box choice, error.ActualValue)
