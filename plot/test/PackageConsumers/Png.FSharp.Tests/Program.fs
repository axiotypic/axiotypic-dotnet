// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.Buffers.Binary
open System.IO
open Axiotypic.Drawing
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Raster
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let figure = Plots.points [| 1; 2; 3 |] [| 2; 4; 3 |] |> Figure.single |> Figure.withTitle "Counts"

let layout = figure.Layout(SizeD(240., 160.), TextStyle(DejaVuSans.Regular, 12.))

for scale in [ 1; 2 ] do
    use output = new MemoryStream()
    layout.WritePng(output, scale = float scale)
    let png = output.ToArray()

    if not output.CanWrite || png[..7] <> [| 137uy; 80uy; 78uy; 71uy; 13uy; 10uy; 26uy; 10uy |] then
        failwith "Expected a PNG in an open stream."

    let width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4))
    let height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4))

    if width <> 240 * scale || height <> 160 * scale then failwith "Wrong PNG dimensions."

    Console.WriteLine(Convert.ToHexString(png, 16, 8))

let mixed = new MemoryStream()
layout.WriteSvg(mixed, [ "layer-1" ], scale = 2.)
let images = Text.Encoding.UTF8.GetString(mixed.ToArray()).Split("<image ").Length - 1

if not mixed.CanWrite || images <> 1 then failwith "Expected one image in an open stream."
Console.WriteLine images
