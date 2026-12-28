#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let x = Column.ofArray [| 0; 1; 2; 3; 4 |]
let lower = Column.ofOptions [| Some 1; Some 2; None; Some 2; Some 1 |]
let upper = Column.ofArray [| 5; 6; 99; 6; 5 |]

let band = Mark.bandColumns x lower upper |> Mark.withKey "limits" |> Mark.withOpacity 0.5
let line = Mark.lineColumns x (Column.ofArray [| 3; 4; 5; 4; 3 |])
let figure = Panel.create [ band; line ] |> Figure.single |> Figure.withTitle "Range over time"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "BandWithAMissingBound.svg")

do
    use output = File.Create path
    PlotSvg.Write(figure, output)

printfn "%s" path
