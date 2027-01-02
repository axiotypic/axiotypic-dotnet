// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Numerics.Tensors
open Axiotypic
open Axiotypic.Drawing
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions
open Axiotypic.Plot

/// Makes explicit histogram intervals.
[<RequireQualifiedAccess>]
module Bins =
    /// Copies at least two finite edges in increasing order.
    let edges (edges: 'T array) : Bins = Bins.Edges<'T> edges

[<RequireQualifiedAccess>]
module Mark =
    let area (baseline: 'Y) (x: 'X array) (y: 'Y array) : Layer = Mark.Area(x, y, baseline)

    let areaColumns (baseline: 'Y) (x: Column<'X>) (y: Column<'Y>) : Layer = Mark.Area(x, y, baseline)

    let step (position: StepPosition) (x: 'X array) (y: 'Y array) : Layer = Mark.Step(x, y, position)

    let stepColumns (position: StepPosition) (x: Column<'X>) (y: Column<'Y>) : Layer = Mark.Step(x, y, position)

    let text (x: 'X array) (y: 'Y array) (labels: (string | null) array) : Layer = Mark.Text(x, y, labels)

    let textColumns (x: Column<'X>) (y: Column<'Y>) (labels: Column<string>) : Layer = Mark.Text(x, y, labels)

    let residuals (fitted: float array) (residuals: float array) : Layer =
        System.ArgumentNullException.ThrowIfNull(fitted, nameof fitted)
        System.ArgumentNullException.ThrowIfNull(residuals, nameof residuals)
        Mark.Residuals(System.ReadOnlySpan<float>(fitted), System.ReadOnlySpan<float>(residuals))

    let residualsOfFit (fit: Axiotypic.Numerics.LinearAlgebra.LeastSquaresResult) : Layer = Mark.Residuals fit

    let functionCurve (domain: Axiotypic.Range<float>) (sampleCount: int) (f: float -> float) : Layer =
        System.ArgumentNullException.ThrowIfNull(f, nameof f)
        Mark.Function(System.Func<float, float>(f), domain, sampleCount)

    let contours (x: float array) (y: float array) (values: inref<ReadOnlyTensorSpan<float>>) : Layer =
        Mark.Contours(x, y, &values)

    let contoursAt
        (levels: float array)
        (x: float array)
        (y: float array)
        (values: inref<ReadOnlyTensorSpan<float>>)
        : Layer =
        System.ArgumentNullException.ThrowIfNull(levels, nameof levels)
        Mark.Contours(x, y, &values, levels)

    let functionContours
        (x: Axiotypic.Range<float>)
        (y: Axiotypic.Range<float>)
        (xCount: int)
        (yCount: int)
        (f: float -> float -> float)
        : Layer =
        System.ArgumentNullException.ThrowIfNull(f, nameof f)
        Mark.Contours(System.Func<float, float, float>(f), x, y, xCount, yCount)

    let functionContoursAt
        (levels: float array)
        (x: Axiotypic.Range<float>)
        (y: Axiotypic.Range<float>)
        (xCount: int)
        (yCount: int)
        (f: float -> float -> float)
        : Layer =
        System.ArgumentNullException.ThrowIfNull(levels, nameof levels)
        System.ArgumentNullException.ThrowIfNull(f, nameof f)
        Mark.Contours(System.Func<float, float, float>(f), x, y, xCount, yCount, levels)

    let qqPlot (distribution: ContinuousDistribution) (values: 'T array) : Layer = Mark.QqPlot(values, distribution)

    let qqPlotColumn
        (distribution: ContinuousDistribution)
        (missing: MissingObservationHandling)
        (values: Column<'T>)
        : Layer =
        Mark.QqPlot(values, distribution, missing)

    let ecdf (values: 'T array) : Layer = Mark.Ecdf<'T>(values)

    let ecdfColumn (missing: MissingObservationHandling) (values: Column<'T>) : Layer = Mark.Ecdf(values, missing)

    let points (x: 'X array) (y: 'Y array) : Layer = Mark.Points(x, y)

    let pointsColumns (x: Column<'X>) (y: Column<'Y>) : Layer = Mark.Points(x, y)

    let pointsBy (x: 'T -> 'X) (y: 'T -> 'Y) (rows: 'T seq) : Layer =
        // The delegates passed to C# are non-null even when the functions they wrap are null.
        System.ArgumentNullException.ThrowIfNull(x, nameof x)
        System.ArgumentNullException.ThrowIfNull(y, nameof y)
        Mark.Points(rows, x, y)

    let line (x: 'X array) (y: 'Y array) : Layer = Mark.Line(x, y)

    let lineColumns (x: Column<'X>) (y: Column<'Y>) : Layer = Mark.Line(x, y)

    let lineBy (x: 'T -> 'X) (y: 'T -> 'Y) (rows: 'T seq) : Layer =
        System.ArgumentNullException.ThrowIfNull(x, nameof x)
        System.ArgumentNullException.ThrowIfNull(y, nameof y)
        Mark.Line(rows, x, y)

    let fittedLine (fit: LinearRegressionResult) (domain: Range<'T>) : Layer = Mark.FittedLine(fit, domain)

    let withTitle (title: string) (layer: Layer) : Layer = layer.WithTitle title

    let withColor (color: Rgba32) (layer: Layer) : Layer = layer.WithColor color

    let withColorValues (values: 'T array) (layer: Layer) : Layer = layer.WithColorValues values

    let withColorValuesColumn (values: Column<'T>) (layer: Layer) : Layer = layer.WithColorValues values

    let withOpacity (opacity: float) (layer: Layer) : Layer = layer.WithOpacity opacity

    let withLineWidth (width: float) (layer: Layer) : Layer = layer.WithLineWidth width

    let withDashes (dashes: LineDashes) (layer: Layer) : Layer = layer.WithDashes dashes

    let withMarker (shape: MarkerShape) (layer: Layer) : Layer = layer.WithMarker shape

    let withMarkerSize (diameter: float) (layer: Layer) : Layer = layer.WithMarkerSize diameter

    let withFillPattern (pattern: FillPattern) (layer: Layer) : Layer = layer.WithFillPattern pattern

    let withTextPlacement (placement: TextPlacement) (distance: float) (layer: Layer) : Layer =
        layer.WithTextPlacement(placement, distance)

    let withCellLabels (format: TickFormat) (layer: Layer) : Layer = layer.WithCellLabels format

    let withKey (key: string) (layer: Layer) : Layer = layer.WithKey key

    let histogram (bins: Bins) (scale: HistogramScale) (values: 'T array) : Layer =
        Mark.Histogram<'T>(values, bins, scale)

    let histogramColumn
        (bins: Bins)
        (scale: HistogramScale)
        (missing: MissingObservationHandling)
        (values: Column<'T>)
        : Layer =
        Mark.Histogram(values, bins, scale, missing)

    let counts (missing: MissingObservationHandling) (values: Column<'T>) : Layer = Mark.Counts(values, missing)

    let countsArray (values: 'T array) : Layer = Mark.Counts<'T>(values)

    let countsColumn (missing: MissingObservationHandling) (values: Column<'T>) : Layer = Mark.Counts(values, missing)

    let boxPlot (values: 'T array) : Layer = Mark.BoxPlot values

    let boxPlotColumn (missing: MissingObservationHandling) (values: Column<'T>) : Layer = Mark.BoxPlot(values, missing)

    let boxPlotBy (categories: 'Key array) (values: 'T array) : Layer = Mark.BoxPlot(categories, values)

    let boxPlotByColumns (missing: MissingObservationHandling) (categories: Column<'Key>) (values: Column<'T>) : Layer =
        Mark.BoxPlot(categories, values, missing)

    let heatMap (x: 'X array) (y: 'Y array) (values: 'T array) : Layer = Mark.HeatMap<'X, 'Y, 'T>(x, y, values)

    let heatMapColumns (x: Column<'X>) (y: Column<'Y>) (values: Column<'T>) : Layer = Mark.HeatMap(x, y, values)

    let heatMapOfMatrix (x: 'X array) (y: 'Y array) (values: inref<ReadOnlyTensorSpan<'T>>) : Layer =
        Mark.HeatMap(x, y, &values)

    let violin (values: 'T array) : Layer = Mark.Violin values

    let violinWith (options: ViolinOptions) (values: 'T array) : Layer = Mark.Violin(values, options)

    let violinColumn (options: ViolinOptions) (missing: MissingObservationHandling) (values: Column<'T>) : Layer =
        Mark.Violin(values, missing, options)

    let violinBy (categories: 'Key array) (values: 'T array) : Layer = Mark.Violin(categories, values)

    let violinByWith (options: ViolinOptions) (categories: 'Key array) (values: 'T array) : Layer =
        Mark.Violin(categories, values, options)

    let violinByColumns
        (options: ViolinOptions)
        (missing: MissingObservationHandling)
        (categories: Column<'Key>)
        (values: Column<'T>)
        : Layer =
        Mark.Violin(categories, values, missing, options)

    let bars (categories: 'T array) (heights: 'Y array) : Layer = Mark.Bars(categories, heights)

    let barsColumns (categories: Column<'T>) (heights: Column<'Y>) : Layer = Mark.Bars(categories, heights)

    let ruleX (value: 'T) : Layer = Mark.RuleX value

    let ruleY (value: 'T) : Layer = Mark.RuleY value

    let rectangles (x0: 'X array) (x1: 'X array) (y0: 'Y array) (y1: 'Y array) : Layer = Mark.Rectangles(x0, x1, y0, y1)

    let uncertaintyBand (interval: BandInterval) (positions: 'P array) (lower: 'T array) (upper: 'T array) : Layer =
        Mark.Band(positions, lower, upper, interval)

    let uncertaintyBandColumns
        (interval: BandInterval)
        (positions: Column<'P>)
        (lower: Column<'T>)
        (upper: Column<'T>)
        : Layer =
        Mark.Band(positions, lower, upper, interval)

    let bandColumns (positions: Column<'P>) (lower: Column<'T>) (upper: Column<'T>) : Layer =
        Mark.Band(positions, lower, upper)

    let band (positions: 'P array) (lower: 'T array) (upper: 'T array) : Layer = Mark.Band(positions, lower, upper)

    let rangeXColumns (caps: bool) (positions: Column<'P>) (lower: Column<'T>) (upper: Column<'T>) : Layer =
        Mark.RangeX(positions, lower, upper, caps)

    let rangeX (caps: bool) (positions: 'P array) (lower: 'T array) (upper: 'T array) : Layer =
        Mark.RangeX(positions, lower, upper, caps)

    let rangeYColumns (caps: bool) (positions: Column<'P>) (lower: Column<'T>) (upper: Column<'T>) : Layer =
        Mark.RangeY(positions, lower, upper, caps)

    let rangeY (caps: bool) (positions: 'P array) (lower: 'T array) (upper: 'T array) : Layer =
        Mark.RangeY(positions, lower, upper, caps)
