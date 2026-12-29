#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Statistics.Distributions
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let bins = Bins.edges [| 0; 1; 2; 3; 4 |]
let bars =
    [| 0.5; 1.; 1.5; 1.75; 2.; 2.5; 2.75; 3.5 |]
    |> Mark.histogram bins HistogramScale.Density
    |> Mark.withTitle "Sample"
    |> Mark.withOpacity 0.5

let model = TriangularDistribution(0., 2., 4.)
let curve = Mark.functionCurve (Range<float>(0., 4.)) 9 model.Density |> Mark.withKey "model" |> Mark.withTitle "Model"

let figure =
    Panel.create [ bars; curve ]
    |> Panel.withY (Axis.linear |> Axis.withTitle "Density")
    |> Figure.single
    |> Figure.withTitle "Observed and model densities"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "FunctionCurve.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
