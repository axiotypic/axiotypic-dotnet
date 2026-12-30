#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Plot.FSharp

let y =
    Axis.linearBetween (Range<int>(-12, 12))
    |> Axis.withTitle "Residual"
    |> Axis.withTickLabels [| -10; 0; 10 |] [| "−10"; "0"; "10" |]
    |> Axis.withGridLines true

let figure =
    Plots.residuals [| 1.; 3.; 21. |] [| 9.; -10.; 1. |]
    |> Panel.withY y
    |> Figure.single
    |> Figure.withTitle "Residuals against fitted values"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "Residuals.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
