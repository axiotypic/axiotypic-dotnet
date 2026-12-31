#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Plot.FSharp

let figure =
    Mark.rangeY false [| 1; 10; 100 |] [| 0; 1; 4 |] [| 1; 4; 9 |]
    |> Mark.withKey "limits"
    |> Panel.single
    |> Panel.withX (Axis.log10 |> Axis.withTitle "Dose (mg)" |> Axis.withGridLines true)
    |> Panel.withY (Axis.squareRootBetween (Range<int>(0, 9)) |> Axis.withTitle "Count" |> Axis.withGridLines true)
    |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "NonlinearAxes.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
