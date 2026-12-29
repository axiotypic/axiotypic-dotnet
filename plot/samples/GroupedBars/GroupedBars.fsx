#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let days = [| "Mon"; "Tue"; "Wed" |]
let morning = Mark.bars days [| 4; 2; 6 |] |> Mark.withTitle "Morning"
let evening = Mark.bars days [| 3; 5; 2 |] |> Mark.withTitle "Evening"

let figure =
    Panel.create [ morning; evening ]
    |> Panel.withBarLayout BarLayout.Grouped
    |> Figure.single
    |> Figure.withTitle "Orders by shift"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "GroupedBars.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
