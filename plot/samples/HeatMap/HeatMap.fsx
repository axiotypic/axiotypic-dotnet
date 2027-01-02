#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open System.Numerics.Tensors
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let terms = [| "Autumn"; "Spring"; "Summer" |]
let schools = [| "Ash Road"; "Bridge"; "Castle" |]

// A row for each school and a column for each term. NaN marks a term without a test.
let change = [| -1.; -0.25; 0.5; 0.; nan; 0.75; 0.25; 0.5; 1. |]

let scale = ColorScale.around 0. |> ColorScale.withTitle "Change in score" |> ColorScale.withMissingLabel "No test"

// A tensor span cannot be a value at the top level of a script.
let heatMap () =
    let matrix = ReadOnlyTensorSpan<float>(change, ReadOnlySpan [| 3n; 3n |])
    Mark.heatMapOfMatrix terms schools &matrix

let figure =
    heatMap ()
    |> Mark.withCellLabels TickFormat.Automatic
    |> Mark.withKey "change"
    |> Panel.single
    |> Panel.withX (Axis.category |> Axis.withTitle "Term")
    |> Panel.withY (Axis.category |> Axis.withTitle "School")
    |> Panel.withColorScale scale
    |> Figure.single
    |> Figure.withTitle "Change in reading score by school and term"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "HeatMap.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
