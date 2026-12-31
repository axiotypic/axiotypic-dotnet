#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let figure =
    Mark.ecdf [| 4; 1; 2; 2; 4; 4 |]
    |> Mark.withKey "readings"
    |> Mark.withTitle "Readings"
    |> Panel.single
    |> Panel.withX (Axis.linearBetween (Range<int>(0, 5)) |> Axis.withTitle "Value")
    |> Panel.withY (
        Axis.linear |> Axis.withTitle "Cumulative probability" |> Axis.withTickFormat (TickFormat.Percent 0)
    )
    |> Figure.single
    |> Figure.withTitle "Observed values"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "Ecdf.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
