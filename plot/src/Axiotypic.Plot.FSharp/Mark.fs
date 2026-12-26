// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic
open Axiotypic.Numerics
open Axiotypic.Numerics.Statistics
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Mark =
    let pointsColumns (x: Column<'X>) (y: Column<'Y>) : Layer = Mark.Points(x, y)

    let lineColumns (x: Column<'X>) (y: Column<'Y>) : Layer = Mark.Line(x, y)

    let fittedLine (fit: LinearRegressionResult) (domain: Range<'T>) : Layer = Mark.FittedLine(fit, domain)

    let withTitle (title: string) (layer: Layer) : Layer = layer.WithTitle title

    let withKey (key: string) (layer: Layer) : Layer = layer.WithKey key
