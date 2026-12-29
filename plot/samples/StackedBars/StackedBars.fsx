#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let days = [| "Mon"; "Tue"; "Wed" |]
let north = Mark.bars days [| 3; -2; 4 |] |> Mark.withTitle "North"
let south = Mark.bars days [| 2; -4; -1 |] |> Mark.withTitle "South"

let figure =
    Panel.create [ north; south ]
    |> Panel.withBarLayout BarLayout.Stacked
    |> Figure.single
    |> Figure.withTitle "Change in stock"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "StackedBars.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
