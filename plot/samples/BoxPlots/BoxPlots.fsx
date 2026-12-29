#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let routes = [| "North"; "South"; "North"; "South"; "North"; "South"; "North"; "South"; "North" |]
let minutes = [| 2; 3; 3; 5; 4; 7; 5; 9; 14 |]
let figure =
    Plots.boxPlotBy routes minutes
    |> Panel.withY (Axis.linear |> Axis.withTitle "Wait (min)")
    |> Figure.single
    |> Figure.withTitle "Waiting times by route"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "BoxPlots.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
