#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let rows = [| 1., 3.; nan, 40.; 50., nan; 4., 6. |]
let figure = rows |> Plots.pointsBy fst snd |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "RecordSelectorsKeepOnlyCompletePairs.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
