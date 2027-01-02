#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Plot.FSharp

let dose =
    Axis.log10Between (Range<int>(1, 100))
    |> Axis.withTitle "Dose (mg)"
    |> Axis.withMinorTicks [| 2; 5; 20; 50 |]
    |> Axis.withGridLines true
    |> Axis.withMinorGridLines true

let response =
    Axis.linearBetween (Range<int>(0, 50))
    |> Axis.withTitle "Response (%)"
    |> Axis.withMinorTicks [| 5; 15; 25; 35; 45 |]
    |> Axis.withGridLines true

let figure =
    Plots.points [| 2; 20; 50 |] [| 12; 31; 46 |]
    |> Panel.withX dose
    |> Panel.withY response
    |> Figure.single
    |> Figure.withTitle "Response by dose"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "MinorTicks.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
