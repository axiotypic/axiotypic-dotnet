#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let regions = [| "West"; "East" |]
let bars = Mark.bars regions [| 2; 3 |] |> Mark.withTitle "Sales"

let points = Mark.pointsColumns (Column.ofArray regions) (Column.ofArray [| 1; 2 |]) |> Mark.withTitle "Sales"

let figure =
    Panel.create [ bars; points ]
    |> Panel.withX Axis.category
    |> Figure.single
    |> Figure.withTheme PlotTheme.Dark
    |> Figure.withDescription "Sales by region"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "SharedLegend.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
