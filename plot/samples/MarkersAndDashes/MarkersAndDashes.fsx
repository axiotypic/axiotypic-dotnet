#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let day = Column.ofArray [| 1; 2; 3 |]
let output = Column.ofArray [| 11; 15; 14 |]

let tolerance =
    Mark.rectangles [| 1 |] [| 3 |] [| 10 |] [| 14 |]
    |> Mark.withTitle "Tolerance"
    |> Mark.withOpacity 0.3
    |> Mark.withFillPattern FillPattern.HorizontalLines

let planned =
    Mark.lineColumns day (Column.ofArray [| 10; 12; 14 |])
    |> Mark.withTitle "Planned"
    |> Mark.withDashes LineDashes.LongDashed

let measured = Mark.lineColumns day output |> Mark.withTitle "Measured" |> Mark.withDashes LineDashes.Solid

let readings =
    Mark.pointsColumns day output
    |> Mark.withTitle "Measured"
    |> Mark.withMarker MarkerShape.Diamond
    |> Mark.withMarkerSize 10.

let figure = Panel.create [ tolerance; planned; measured; readings ] |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "MarkersAndDashes.svg")

do
    use file = File.Create path
    figure.WriteSvg(file)

printfn "%O" figure
printfn "%s" path
