#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open System.Numerics.Tensors
open Axiotypic.Numerics
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let frame = DataFrame()
frame.Add(Series<float>([| 2.; 4. |], name = "dose"))
let dose = Source.ofFrame frame |> Source.column<float> "dose"

let readings =
    // A stride of two selects 3 and 5 from the four values.
    let view = ReadOnlyTensorSpan<float>([| 3.; 7.; 5.; 9. |], ReadOnlySpan [| 2n |], ReadOnlySpan [| 2n |])
    Column.ofTensor &view

let figure = Plots.pointsColumns dose readings |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "FrameAndTensor.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
