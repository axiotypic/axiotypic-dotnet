#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

// Converting either pair to float would make its two values equal.
let first = 1L <<< 53
let ids = [| first; first + 1L |]
let seconds = [| 1M; 1.0000000000000001M |]

let figure = Plots.line ids seconds |> Panel.withX (Axis.linear |> Axis.reverse) |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "DecimalSecondsAndLargeIntegers.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
