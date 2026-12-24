// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic
open Axiotypic.Numerics
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Mark =
    let pointsColumns (x: Column<'X>) (y: Column<'Y>) : Layer = Mark.Points(x, y)

    let lineColumns (x: Column<'X>) (y: Column<'Y>) : Layer = Mark.Line(x, y)

    let fittedLine (fit: LinearRegressionResult) (domain: Range<'T>) : Layer = Mark.FittedLine(fit, domain)

    let barsColumns (categories: Column<'X>) (heights: Column<'Y>) : Layer = Mark.Bars(categories, heights)

    let countsColumn (values: Column<'T>) : Layer = Mark.Counts values

    let histogram (bins: Bins) (scale: HistogramScale) (values: 'T array) : Layer = Mark.Histogram(values, bins, scale)

    let histogramColumn (missing: MissingValues) (bins: Bins) (scale: HistogramScale) (values: Column<'T>) : Layer =
        Mark.Histogram(values, bins, scale, missing)

    let rectangles (left: Column<'X>) (right: Column<'X>) (bottom: Column<'Y>) (top: Column<'Y>) : Layer =
        Mark.Rectangles(left, right, bottom, top)

    let ruleX (value: 'T) : Layer = Mark.RuleX value

    let ruleY (value: 'T) : Layer = Mark.RuleY value

    let withTitle (title: string) (layer: Layer) : Layer = layer.WithTitle title

    let withKey (key: string) (layer: Layer) : Layer = layer.WithKey key
