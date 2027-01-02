#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let east = Column.ofArray [| 0; 1; 2; 3; 4; 5 |]
let north = Column.ofArray [| 2; 4; 1; 3; 5; 2 |]
let moisture = Column.ofOptions [| Some 12; Some 18; Some 25; None; Some 31; Some 44 |]

let scale =
    ColorScale.lowToHighBetween (Range<int>(10, 40))
    |> ColorScale.withTitle "Moisture (%)"
    |> ColorScale.withMissingLabel "Not measured"

let figure =
    Mark.pointsColumns east north
    |> Mark.withColorValuesColumn moisture
    |> Mark.withMarkerSize 12.
    |> Mark.withKey "samples"
    |> Panel.single
    |> Panel.withX (Axis.linear |> Axis.withTitle "East (m)")
    |> Panel.withY (Axis.linear |> Axis.withTitle "North (m)")
    |> Panel.withColorScale scale
    |> Figure.single
    |> Figure.withTitle "Soil moisture by position"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "ColoredPoints.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
