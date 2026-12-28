#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let x = Column.ofArray [| 1 |]
let y = Column.ofValueOptions [| (ValueNone: float voption) |]
let figure = Plots.pointsColumns x y |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "NoCompleteRows.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
