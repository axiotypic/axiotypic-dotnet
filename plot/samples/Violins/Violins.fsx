#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Statistics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let north = [| 2; 3; 3; 4; 4; 4; 5; 5; 6; 7; 8; 14 |]
let south = [| 3; 4; 6; 7; 8; 9; 9; 10; 10; 11; 12; 13 |]
let west = [| 5; 6; 6 |]

let routes =
    Array.concat
        [
            Array.replicate north.Length "North"
            Array.replicate south.Length "South"
            Array.replicate west.Length "West"
        ]

// A wait cannot be negative.
let options = ViolinOptions(Density = KernelDensityOptions(Lower = 0.))

let figure =
    Mark.violinByWith options routes (Array.concat [ north; south; west ])
    |> Mark.withKey "waits"
    |> Panel.single
    |> Panel.withY (Axis.linearBetween (Range<int>(0, 20)) |> Axis.withTitle "Wait (min)")
    |> Figure.single
    |> Figure.withTitle "Distribution of waiting times by route"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "Violins.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
