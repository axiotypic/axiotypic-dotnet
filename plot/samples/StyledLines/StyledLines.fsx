#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Drawing
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let day = Column.ofArray [| 1; 2; 3 |]

let simulated =
    Mark.lineColumns day (Column.ofArray [| 2; 4; 3 |])
    |> Mark.withTitle "Simulated"
    |> Mark.withColor (Rgba32(0uy, 114uy, 178uy, 255uy))
    |> Mark.withOpacity 0.5
    |> Mark.withLineWidth 1.

let observed =
    Mark.lineColumns day (Column.ofArray [| 1; 3; 5 |])
    |> Mark.withTitle "Observed"
    |> Mark.withColor (Rgba32(180uy, 60uy, 0uy, 255uy))
    |> Mark.withLineWidth 3.

let figure = Panel.create [ simulated; observed ] |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "StyledLines.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
