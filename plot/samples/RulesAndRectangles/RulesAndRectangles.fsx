#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let figure =
    Mark.rectangles [| 0; 1 |] [| 1; 3 |] [| -1; 0 |] [| 2; 1 |]
    |> Panel.single
    |> Panel.add (Mark.ruleX 2)
    |> Panel.add (Mark.ruleY 0)
    |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "RulesAndRectangles.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
