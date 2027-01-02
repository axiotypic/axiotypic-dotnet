#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System
open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let dates =
    [|
        DateTimeOffset(2024, 2, 1, 2, 0, 0, TimeSpan.FromHours 2.0)
        DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero)
        DateTimeOffset(2024, 3, 31, 20, 0, 0, TimeSpan.FromHours -4.0)
    |]

let x = Axis.utc |> Axis.withTitle "Date" |> Axis.withUtcTicks dates |> Axis.withTickFormat TickFormat.Date

let figure =
    Mark.rangeY false dates [| 1; 2; 3 |] [| 3; 4; 5 |]
    |> Mark.withKey "forecast"
    |> Panel.single
    |> Panel.withX x
    |> Figure.single

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "UtcAxis.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
