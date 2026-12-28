#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let sensor x y =
    Mark.lineColumns (Column.ofArray x) (Column.ofArray y)
    |> Mark.withKey "sensor"
    |> Mark.withTitle "Temperature"
    |> Panel.single

let first = sensor [| 0; 2 |] [| 12; 16 |]
let second = sensor [| 1; 4 |] [| 10; 18 |]

let figure =
    Figure.grid 1 2 [ Some first; Some second ]
    |> Figure.withSharedX AxisSharing.Grid
    |> Figure.withSharedY AxisSharing.Row
    |> Figure.withSharedLegend true

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "SharedPanels.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
