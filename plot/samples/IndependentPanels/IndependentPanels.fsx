#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let height =
    Mark.rangeY false [| 1; 2 |] [| 10; 20 |] [| 15; 25 |]
    |> Mark.withKey "limits"
    |> Panel.single
    |> Panel.withY (Axis.linear |> Axis.withTitle "Height (cm)")

let mass =
    Mark.rangeY false [| 1; 2 |] [| 3; 4 |] [| 5; 6 |]
    |> Mark.withKey "limits"
    |> Panel.single
    |> Panel.withY (Axis.linear |> Axis.withTitle "Mass (g)")

let time = Plots.line [| 1; 2 |] [| 7; 9 |] |> Panel.withY (Axis.linear |> Axis.withTitle "Time (s)")
let figure = Figure.grid 2 2 [ Some height; Some mass; None; Some time ] |> Figure.withTitle "Measurements"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "IndependentPanels.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
