#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let figure =
    MeasuredPlot.line [| 0.<s>; 1.<s> |] [| 1.<m>; 3.<m> |]
    |> MeasuredPlot.withTitles "Time (s)" "Distance (m)"
    |> MeasuredPlot.withYLimits 0.<m> 4.<m>
    |> MeasuredPlot.toPanel
    |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "MeasuredLimits.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
