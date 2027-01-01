#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../Build.fsx"
#load "../References.fsx"

open System.IO
open Axiotypic
open Axiotypic.Plot.FSharp

// The root mean squared error of the line for the points (-1, -1), (0, 1) and (1, 0).
let error slope intercept = sqrt (0.5 + 2. * (slope - 0.5) ** 2. / 3. + intercept * intercept)

let figure =
    Plots.surfaceFunction (Range<float>(-2., 3.)) (Range<float>(-1.5, 1.5)) 51 31 error
    |> SurfacePanel.withX (Axis.linear |> Axis.withTitle "Slope")
    |> SurfacePanel.withY (Axis.linear |> Axis.withTitle "Intercept")
    |> SurfacePanel.withZ (Axis.linearBetween (Range<float>(0., 3.)) |> Axis.withTitle "Error")
    |> SurfacePanel.withView 30. 30.
    |> Figure.ofSurface
    |> Figure.withTitle "Error by slope and intercept"

let directory = Directory.CreateDirectory(defaultArg (Array.tryItem 1 fsi.CommandLineArgs) "artifacts/plots")
let path = Path.Combine(directory.FullName, "Surface.svg")

do
    use output = File.Create path
    figure.WriteSvg(output)

printfn "%O" figure
printfn "%s" path
