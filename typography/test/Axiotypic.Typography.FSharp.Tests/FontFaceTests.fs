// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Typography.FSharp.Tests.FontFaceTests

open System
open System.IO
open Axiotypic.Typography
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
