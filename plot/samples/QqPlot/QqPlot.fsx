#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Statistics.Distributions
open Axiotypic.Plot.FSharp

let figure =
    Mark.qqPlot NormalDistribution.Standard [| 1; 0; -1; 0 |]
    |> Mark.withKey "scores"
    |> Panel.single
    |> Panel.withX (Axis.linearBetween (Range<int>(-2, 2)) |> Axis.withTitle "Standard normal quantile")
    |> Panel.withY (Axis.linearBetween (Range<int>(-2, 2)) |> Axis.withTitle "Observed score")
    |> Figure.single
    |> Figure.withTitle "Normal quantile comparison"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "QqPlot.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
