#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let residuals x y errors =
    Mark.points x y
    |> Mark.withColorValues errors
    |> Mark.withMarkerSize 12.
    |> Mark.withKey "residuals"
    |> Panel.single

let first =
    residuals [| 1; 2; 3 |] [| 1; 3; 2 |] [| -10; 0; 10 |]
    |> Panel.withColorScale (ColorScale.around 0 |> ColorScale.withTitle "Residual (mm)")

let second = residuals [| 1; 3 |] [| 2; 1 |] [| 0; 10 |]
let figure = Figure.grid 1 2 [ Some first; Some second ] |> Figure.withSharedColorScale true

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "SharedColors.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
