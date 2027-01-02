// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Numerics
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
    val edges: edges: 'T array -> Bins when 'T: not null

/// Makes and changes the layers of a panel.
[<RequireQualifiedAccess>]
module Mark =
    /// Fills between the curve and a horizontal baseline. Values can cross the baseline.
    val area: baseline: 'Y -> x: 'X array -> y: 'Y array -> Layer when 'X: not null and 'Y: not null

    /// Fills between the curve and a horizontal baseline. Values can cross the baseline.
    val areaColumns: baseline: 'Y -> x: Column<'X> -> y: Column<'Y> -> Layer when 'X: not null and 'Y: not null

    /// Joins successive observations with a step that changes at the chosen end of each interval.
    val step: position: StepPosition -> x: 'X array -> y: 'Y array -> Layer when 'X: not null and 'Y: not null

    /// Joins successive observations with a step that changes at the chosen end of each interval.
    val stepColumns:
        position: StepPosition -> x: Column<'X> -> y: Column<'Y> -> Layer when 'X: not null and 'Y: not null

    /// Writes a label at each position. A null or blank label leaves its row out. Raises ArgumentException for different lengths.
    val text: x: 'X array -> y: 'Y array -> labels: (string | null) array -> Layer when 'X: not null and 'Y: not null

    /// Writes a label at each position. A row with a missing value or a blank label is left out.
    /// Raises ArgumentException for different lengths.
    val textColumns:
        x: Column<'X> -> y: Column<'Y> -> labels: Column<string> -> Layer when 'X: not null and 'Y: not null

    /// Copies the fitted values and signed residuals in observation order. Incomplete pairs are omitted.
    val residuals: fitted: float array -> residuals: float array -> Layer

    /// Uses the solver's own residuals.
    val residualsOfFit: fit: Axiotypic.Numerics.LinearAlgebra.LeastSquaresResult -> Layer

    /// Samples f once at each grid position including the endpoints. Nonfinite results leave gaps.
    val functionCurve: domain: Axiotypic.Range<float> -> sampleCount: int -> f: (float -> float) -> Layer

    /// Copies a grid of values and draws lines along which they equal round levels inside their range. The tensor has a
    /// row for each y and a column for each x. Positions are finite and increase. Nonfinite values are missing.
    val contours: x: float array -> y: float array -> values: inref<ReadOnlyTensorSpan<float>> -> Layer

    /// Copies a grid of values and draws lines along which they equal the given levels, which are finite and increase.
    val contoursAt:
        levels: float array -> x: float array -> y: float array -> values: inref<ReadOnlyTensorSpan<float>> -> Layer

    /// Samples f once at each position of a grid that includes both ends of each range, for each x at the first y, then at
    /// the second y and so on. Draws lines along which the results equal round levels. Nonfinite results are missing.
    val functionContours:
        x: Axiotypic.Range<float> ->
        y: Axiotypic.Range<float> ->
        xCount: int ->
        yCount: int ->
        f: (float -> float -> float) ->
            Layer

    /// Samples f as functionContours does, and draws lines along which the results equal the given levels.
    val functionContoursAt:
        levels: float array ->
        x: Axiotypic.Range<float> ->
        y: Axiotypic.Range<float> ->
        xCount: int ->
        yCount: int ->
        f: (float -> float -> float) ->
            Layer

    /// Compares ordered observations with distribution quantiles at midpoint probabilities.
    val qqPlot: distribution: ContinuousDistribution -> values: 'T array -> Layer when 'T: not null

    /// A Q–Q plot with an explicit policy for missing observations.
    val qqPlotColumn:
        distribution: ContinuousDistribution -> missing: MissingValues -> values: Column<'T> -> Layer when 'T: not null

    /// Copies the observations for a right-continuous empirical cumulative distribution.
    val ecdf: values: 'T array -> Layer when 'T: not null

    /// The share of the sample at or below each distinct value, with an explicit missing value policy.
    val ecdfColumn: missing: MissingValues -> values: Column<'T> -> Layer when 'T: not null

    /// A point for each pair of values. Copies both arrays. Raises ArgumentException for different lengths.
    val points: x: 'X array -> y: 'Y array -> Layer when 'X: not null and 'Y: not null

    /// A point for each row of two columns. Raises ArgumentException for different lengths.
    val pointsColumns: x: Column<'X> -> y: Column<'Y> -> Layer when 'X: not null and 'Y: not null

    /// A point for each record, with a function to select each position. Reads the records once. Raises
    /// ArgumentNullException for a null sequence or selector. Exceptions from the sequence or selectors propagate.
    val pointsBy: x: ('T -> 'X) -> y: ('T -> 'Y) -> rows: 'T seq -> Layer when 'X: not null and 'Y: not null

    /// A line through the pairs of values, in order. Copies both arrays. Raises ArgumentException for different lengths.
    val line: x: 'X array -> y: 'Y array -> Layer when 'X: not null and 'Y: not null

    /// A line through the rows of two columns, in row order. Raises ArgumentException for different lengths.
    val lineColumns: x: Column<'X> -> y: Column<'Y> -> Layer when 'X: not null and 'Y: not null

    /// A line through the records, in order, with a function to select each position. Reads the records once. Raises
    /// ArgumentNullException for a null sequence or selector. Exceptions from the sequence or selectors propagate.
    val lineBy: x: ('T -> 'X) -> y: ('T -> 'Y) -> rows: 'T seq -> Layer when 'X: not null and 'Y: not null

    /// The straight line of an existing fit, from one end of a horizontal range to the other. Raises ArgumentException for
    /// an empty range or an infinite limit.
    val fittedLine:
        fit: LinearRegressionResult -> domain: Range<'T> -> Layer when 'T :> INumber<'T> and 'T :> IMinMaxValue<'T>

    /// The layer with a title for the reader. The order of the titled series chooses their markers, dashes and patterns.
    /// Text layers never form a series or appear in the legend, even with a title.
    /// A layer without a title has discs, solid lines and plain fills, unless you set them.
    val withTitle: title: string -> layer: Layer -> Layer

    /// The layer with this sRGB stroke or fill color in both themes. By default text and untitled rules use the color
    /// of the axes.
    val withColor: color: Rgba32 -> layer: Layer -> Layer

    /// Points with the color of one number each, in row order. Copies the array. The color scale of the panel turns the numbers
    /// into colors, and a color bar shows what they mean. Raises ArgumentException for a different number of values, and
    /// InvalidOperationException for any other mark.
    val withColorValues: values: 'T array -> layer: Layer -> Layer when 'T: not null

    /// Points with the color of one number each from a column. A point whose number is missing has no fill. Raises
    /// ArgumentException for a different number of values, and InvalidOperationException for any other mark.
    val withColorValuesColumn: values: Column<'T> -> layer: Layer -> Layer when 'T: not null

    /// The layer with its color's alpha multiplied by a factor from 0 to 1 inclusive. The default is 1.
    val withOpacity: opacity: float -> layer: Layer -> Layer

    /// A line, step line, fitted line, sampled function, contour, empirical distribution, range, box plot or rule with the given stroke width.
    /// Use a width greater than 0 and at most 8 logical units. The default is 2.
    val withLineWidth: width: float -> layer: Layer -> Layer

    /// A line, step line, fitted line, sampled function, contour, empirical distribution, range, box plot or rule with the given dashes.
    /// LineDashes.Solid draws none. Raises InvalidOperationException for any other mark.
    val withDashes: dashes: LineDashes -> layer: Layer -> Layer

    /// Points, residuals, a Q–Q plot or the outliers of a box plot with the given shape.
    /// Raises InvalidOperationException for any other mark.
    val withMarker: shape: MarkerShape -> layer: Layer -> Layer

    /// Points, residuals, a Q–Q plot or the outliers of a box plot with the area of a disc of the given diameter.
    /// Use a diameter greater than 0 and at most 16 logical units. The default is 6.
    /// Raises InvalidOperationException for any other mark.
    val withMarkerSize: diameter: float -> layer: Layer -> Layer

    /// Bars, counts, a histogram or rectangles with the given pattern over the fill. FillPattern.Plain draws none.
    /// Raises InvalidOperationException for any other mark.
    val withFillPattern: pattern: FillPattern -> layer: Layer -> Layer

    /// Text on this side of its positions, at a distance in logical units from the nearest edge of the text. The default is
    /// TextPlacement.Above and 6. TextPlacement.Center ignores the distance. Raises ArgumentOutOfRangeException for a negative or
    /// nonfinite distance or an unknown placement, and InvalidOperationException for any other mark.
    val withTextPlacement: placement: TextPlacement -> distance: float -> layer: Layer -> Layer

    /// Text with a straight connector to each position, with or without an arrowhead. TextConnector.None removes it.
    /// Raises InvalidOperationException for any other mark.
    val withTextConnector: connector: TextConnector -> layer: Layer -> Layer

    /// A heat map with the number written in each cell, in black or white. TickFormat.Automatic gives all the numbers the same
    /// number of decimal places. A number that does not fit its cell is left out. Raises ArgumentException for a date or time format,
    /// and InvalidOperationException for any other mark.
    val withCellLabels: format: TickFormat -> layer: Layer -> Layer

    /// The layer with a key to find it by. Raises ArgumentException for a key with no text.
    val withKey: key: string -> layer: Layer -> Layer

    /// Groups observations by the supplied edges. Missing rows fail preparation.
    val histogram: bins: Bins -> scale: HistogramScale -> values: 'T array -> Layer when 'T: not null

    /// Groups a column by exact edges, optionally omitting missing rows.
    val histogramColumn:
        bins: Bins -> scale: HistogramScale -> missing: MissingValues -> values: Column<'T> -> Layer when 'T: not null

    /// Counts the levels of a column, including unused categories. The same as countsColumn.
    val counts: missing: MissingValues -> values: Column<'T> -> Layer when 'T: not null

    /// Copies an array and counts each distinct value, in order of first appearance. Missing values fail preparation.
    val countsArray: values: 'T array -> Layer when 'T: not null

    /// Counts the levels of a column, including unused categories, with an explicit missing value policy.
    val countsColumn: missing: MissingValues -> values: Column<'T> -> Layer when 'T: not null

    /// Copies a numeric sample for a vertical box plot with linear quartiles.
    val boxPlot: values: 'T array -> Layer when 'T: not null

    /// Draws a vertical box plot, optionally omitting missing values.
    val boxPlotColumn: missing: MissingValues -> values: Column<'T> -> Layer when 'T: not null

    /// Copies numeric observations for a box plot per category.
    val boxPlotBy: categories: 'Key array -> values: 'T array -> Layer when 'Key: not null and 'T: not null

    /// Draws a box per observed category, optionally omitting incomplete rows.
    val boxPlotByColumns:
        missing: MissingValues -> categories: Column<'Key> -> values: Column<'T> -> Layer
            when 'Key: not null and 'T: not null

    /// Copies the arrays and draws a colored cell for each pair of a column label and a row label. The color scale of the panel turns
    /// the numbers into colors, and a color bar shows what they mean. The first row is at the top, and Axis.reverse puts it at the
    /// bottom. A cell without a number has diagonal lines. Raises ArgumentException for different lengths.
    val heatMap:
        x: 'X array -> y: 'Y array -> values: 'T array -> Layer when 'X: not null and 'Y: not null and 'T: not null

    /// Draws a colored cell for each pair of a column label and a row label. A pair that no row has is a cell without a number. A
    /// row with a missing label is left out. Raises ArgumentException for different lengths.
    val heatMapColumns:
        x: Column<'X> -> y: Column<'Y> -> values: Column<'T> -> Layer
            when 'X: not null and 'Y: not null and 'T: not null

    /// Copies a matrix and draws a colored cell for each of its numbers. The tensor has a row for each y label and a column for
    /// each x label. Raises ArgumentException for another shape or a missing label.
    val heatMapOfMatrix:
        x: 'X array -> y: 'Y array -> values: inref<ReadOnlyTensorSpan<'T>> -> Layer
            when 'X: not null and 'Y: not null and 'T: not null

    /// Copies a numeric sample for a vertical violin plot with equal areas and the default density.
    /// Fewer than ten values, or equal values only, are drawn as points.
    val violin: values: 'T array -> Layer when 'T: not null

    /// Copies a numeric sample for a vertical violin plot with this scale and density.
    /// Raises ArgumentException for invalid options.
    val violinWith: options: ViolinOptions -> values: 'T array -> Layer when 'T: not null

    /// Draws a vertical violin plot, optionally omitting missing values.
    val violinColumn: options: ViolinOptions -> missing: MissingValues -> values: Column<'T> -> Layer when 'T: not null

    /// Copies numeric observations for a violin per category with equal areas and the default density.
    val violinBy: categories: 'Key array -> values: 'T array -> Layer when 'Key: not null and 'T: not null

    /// Copies numeric observations for a violin per category with this scale and density.
    /// Raises ArgumentException for invalid options.
    val violinByWith:
        options: ViolinOptions -> categories: 'Key array -> values: 'T array -> Layer
            when 'Key: not null and 'T: not null

    /// Draws a violin per observed category, optionally omitting incomplete rows.
    val violinByColumns:
        options: ViolinOptions -> missing: MissingValues -> categories: Column<'Key> -> values: Column<'T> -> Layer
            when 'Key: not null and 'T: not null

    /// Draws a bar for each complete row. Raises ArgumentException for different lengths.
    /// A category with two heights fails preparation.
    val bars: categories: 'T array -> heights: 'Y array -> Layer when 'T: not null and 'Y: not null

    /// Draws a bar for each complete category and height pair, retaining declared levels across gaps.
    val barsColumns: categories: Column<'T> -> heights: Column<'Y> -> Layer when 'T: not null and 'Y: not null

    /// Draws a vertical rule. Without a title it is a solid line in the color of the axes, and not a series.
    val ruleX: value: 'T -> Layer when 'T: not null

    /// Draws a horizontal rule. Without a title it is a solid line in the color of the axes, and not a series.
    val ruleY: value: 'T -> Layer when 'T: not null

    /// Copies opposite corners and draws each complete rectangle.
    val rectangles:
        x0: 'X array -> x1: 'X array -> y0: 'Y array -> y1: 'Y array -> Layer when 'X: not null and 'Y: not null

    /// Labels a band of supplied bounds with their meaning, level and coverage.
    val uncertaintyBand:
        interval: BandInterval -> positions: 'P array -> lower: 'T array -> upper: 'T array -> Layer
            when 'P: not null and 'T: not null

    /// Labels a band of supplied columns. Incomplete rows leave gaps.
    val uncertaintyBandColumns:
        interval: BandInterval -> positions: Column<'P> -> lower: Column<'T> -> upper: Column<'T> -> Layer
            when 'P: not null and 'T: not null

    /// Fills between ordered bounds at strictly increasing horizontal positions. Missing values break the band.
    val bandColumns:
        positions: Column<'P> -> lower: Column<'T> -> upper: Column<'T> -> Layer when 'P: not null and 'T: not null

    /// Copies the arrays and fills between ordered bounds at strictly increasing horizontal positions.
    val band: positions: 'P array -> lower: 'T array -> upper: 'T array -> Layer when 'P: not null and 'T: not null

    /// Draws a horizontal interval per complete row, with optional end caps.
    val rangeXColumns:
        caps: bool -> positions: Column<'P> -> lower: Column<'T> -> upper: Column<'T> -> Layer
            when 'P: not null and 'T: not null

    /// Copies the arrays and draws a horizontal interval per complete row, with optional end caps.
    val rangeX:
        caps: bool -> positions: 'P array -> lower: 'T array -> upper: 'T array -> Layer
            when 'P: not null and 'T: not null

    /// Draws a vertical interval per complete row, with optional end caps.
    val rangeYColumns:
        caps: bool -> positions: Column<'P> -> lower: Column<'T> -> upper: Column<'T> -> Layer
            when 'P: not null and 'T: not null

    /// Copies the arrays and draws a vertical interval per complete row, with optional end caps.
    val rangeY:
        caps: bool -> positions: 'P array -> lower: 'T array -> upper: 'T array -> Layer
            when 'P: not null and 'T: not null
