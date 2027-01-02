#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let number = [| 1..12 |]
let energy = [| 13.60m; 24.59m; 5.39m; 9.32m; 8.30m; 11.26m; 14.53m; 13.62m; 17.42m; 21.56m; 5.14m; 7.65m |]
let symbols: (string | null) array = [| "H"; "He"; "Li"; "Be"; "B"; "C"; "N"; "O"; "F"; "Ne"; "Na"; "Mg" |]

let figure =
    Plots.points number energy
    |> Panel.add (
        Mark.text number energy symbols
        |> Mark.withTextPlacement TextPlacement.Above 12.
        |> Mark.withTextConnector TextConnector.Arrow
        |> Mark.withKey "symbols"
    )
    |> Panel.withX (Axis.linear |> Axis.withTitle "Atomic number")
    |> Panel.withY (Axis.linear |> Axis.withTitle "First ionization energy (eV)")
    |> Figure.single
    |> Figure.withTitle "Energy to remove an electron"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "LabeledPoints.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure

let table = (Figure.prepare figure).GetTable("symbols")
let x, y, label = table.Values<int>("x"), table.Values<decimal>("y"), table.Values<string>("label")
printfn $"%2s{table.Names[0]} %5s{table.Names[1]} {table.Names[2]}"

for i in 0 .. label.Length - 1 do
    printfn $"%2d{x[i]} %5M{y[i]} {label[i]}"

printfn "%s" path
