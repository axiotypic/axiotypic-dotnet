#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let east = Column.ofArray [| 0.; 3.; 11. |]
let north = Column.ofArray [| 0.; 4.; -2. |]

let figure =
    Plots.lineColumns east north
    |> Panel.add (Mark.pointsColumns east north)
    |> Panel.withX (Axis.linear |> Axis.withTitle "East (km)")
    |> Panel.withY (Axis.linear |> Axis.withTitle "North (km)")
    |> Panel.withEqualUnits true
    |> Figure.single
    |> Figure.withTitle "Two legs of a route"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "EqualUnits.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
