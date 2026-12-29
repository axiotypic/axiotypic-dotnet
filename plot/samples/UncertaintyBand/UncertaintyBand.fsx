#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let x = [| 0; 1; 2; 3 |]
let interval = BandInterval(IntervalKind.MeanConfidence, 0.95, IntervalCoverage.Pointwise)
let band =
    Mark.uncertaintyBand interval x [| 0; 3; 4; 5 |] [| 4; 5; 6; 9 |] |> Mark.withKey "limits" |> Mark.withOpacity 0.3

let line = Mark.lineColumns (Column.ofArray x) (Column.ofArray [| 2; 4; 5; 7 |])

let figure =
    Panel.create [ band; line ] |> Figure.single |> Figure.withTitle "Mean response with pointwise confidence limits"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "UncertaintyBand.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
