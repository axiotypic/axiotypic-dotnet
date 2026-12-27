// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System
open System.IO
open System.Text
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let figure = Plots.points [| 1; 2; 3 |] [| 2; 4; 3 |] |> Figure.single |> Figure.withTitle "Counts"

let output = new MemoryStream()
PlotSvg.Write(figure, output)
let svg = Encoding.UTF8.GetString(output.ToArray())

if not (svg.Contains("Counts", StringComparison.Ordinal) && svg.Contains("<path", StringComparison.Ordinal)) then
    failwith "Missing title or paths."

Console.WriteLine(svg)
