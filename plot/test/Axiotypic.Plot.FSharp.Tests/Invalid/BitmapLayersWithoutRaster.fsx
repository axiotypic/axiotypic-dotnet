// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

open System.IO
open Axiotypic.Plot.FSharp

let figure = Plots.points [| 1; 2 |] [| 3; 5 |] |> Figure.single

figure.WriteSvg(Stream.Null, [ "layer-1" ], 2.)
