#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open Axiotypic.Numerics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let levels = CategorySet.CreateOrdered(ReadOnlySpan<int>([| 40; 10; 70 |]))
let stage = Column.FromSeries(Series.Create([| 10; 70; 40 |], "stage", levels))
let lower = Column.ofArray [| 1; 2; 4 |]
let upper = Column.ofArray [| 3; 2; 7 |]

let ranges = Mark.rangeXColumns true stage lower upper |> Mark.withKey "limits"
let estimates = Mark.pointsColumns (Column.ofArray [| 2; 2; 5 |]) stage

let figure = Panel.create [ ranges; estimates ] |> Figure.single |> Figure.withTitle "Estimates by stage"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "EstimatesAndRanges.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
