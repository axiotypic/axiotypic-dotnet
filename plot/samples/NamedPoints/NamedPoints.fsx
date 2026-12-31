#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let east = [| 0.4; 1.2; 2.9; 3.6; 4.1; 5.5; 6.2; 7.4; 8.3; 9.1; 9.6 |]
let north = [| 1.1; 3.8; 2.2; 4.9; 0.7; 3.1; 1.6; 4.2; 2.6; 0.9; 3.7 |]

// The sixth stop has no name.
let names = [| "Ashby"; "Brook"; "Castle Hill"; "Dale"; "Elm Row"; null; "Ford"; "Grange"; "Heath"; "Inn"; "Junction" |]

let figure =
    Plots.points east north
    |> Panel.add (Mark.text east north names |> Mark.withKey "names")
    |> Panel.withX (Axis.linear |> Axis.withTitle "East (km)")
    |> Panel.withY (Axis.linear |> Axis.withTitle "North (km)" |> Axis.withMargin 0.1)
    |> Figure.single
    |> Figure.withTitle "Stops on a walk"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "NamedPoints.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
