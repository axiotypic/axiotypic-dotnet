#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open Axiotypic.Numerics
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

// Keep stage 10 between 40 and 70 even though nobody chose it.
let stages = CategorySet.CreateOrdered(ReadOnlySpan<int>([| 40; 10; 70 |]))
let answers = Series.Create([| 70; 40; 70 |], "stage", stages)
let figure = Plots.counts answers |> Figure.single |> Figure.withTitle "Responses by stage"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "OrderedCounts.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
