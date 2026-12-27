#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let values = [| 0.; 1.; 1.; 2.; 4. |]
let edges = [| 0.; 1.; 4. |]

// The bins have different widths. Each bar's area gives its share of the observations.
let figure = values |> Mark.histogram (Bins.edges edges) HistogramScale.Density |> Panel.single |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "Histogram.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
