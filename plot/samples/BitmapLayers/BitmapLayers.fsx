#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"

Sample.publish (System.IO.Path.Combine(__SOURCE_DIRECTORY__, "..")) "Axiotypic.Plot.Raster"

#load "../References.fsx"
#r "../bin/Axiotypic.Drawing.Raster.dll"
#r "../bin/Axiotypic.Plot.Raster.dll"

open System.IO
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Raster

let count = 20_000
let dose = Array.init count (fun i -> 10. * float i / float (count - 1))

let readings key color (noise: float -> float) =
    Mark.points dose (dose |> Array.mapi (fun i x -> 2. * x + noise (float i)))
    |> Mark.withKey key
    |> Mark.withColor color
    |> Mark.withOpacity 0.05

let limit = Mark.ruleY 10. |> Mark.withKey "limit" |> Mark.withLineWidth 3.

let figure =
    Panel.create
        [
            readings "morning" Colors.SteelBlue sin
            limit
            readings "evening" Colors.Maroon (fun i -> 1. + cos (2. * i))
        ]
    |> Panel.withX (Axis.linear |> Axis.withTitle "Dose")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Response")
    |> Figure.single
    |> Figure.withTitle "Response by dose"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "BitmapLayers.svg")

do
    use output = File.Create path

    // A logical inch has 96 units, so this gives 300 pixels per inch.
    figure.WriteSvg(output, [ "morning"; "evening" ], scale = 300. / 96.)

printfn "%O" figure
printfn "%s" path
