#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Plot.FSharp

let observations = [| (-1., -1.); (0., 1.); (1., 0.) |]

let square (value: float) = value * value

// The root mean squared error of a line.
let error slope intercept = observations |> Array.averageBy (fun (x, y) -> square (y - intercept - slope * x)) |> sqrt

let figure =
    Mark.functionContoursAt [| 1.; 1.5; 2.; 2.5 |] (Range<float>(-2., 3.)) (Range<float>(-2., 2.)) 41 33 error
    |> Mark.withKey "error"
    |> Mark.withTitle "Error"
    |> Panel.single
    |> Panel.withX (Axis.linear |> Axis.withTitle "Slope")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Intercept")
    |> Figure.single
    |> Figure.withTitle "Error of a line by slope and intercept"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "Contours.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
