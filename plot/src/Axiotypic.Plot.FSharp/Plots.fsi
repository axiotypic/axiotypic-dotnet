// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open System.Numerics
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.Statistics.Distributions
open Axiotypic.Plot

/// Makes a panel in a single call. Paired inputs must have equal lengths or the call raises ArgumentException.
[<RequireQualifiedAccess>]
module Plots =
    /// Fills between the curve and a horizontal baseline. Values can cross the baseline.
    val area: baseline: 'Y -> x: 'X array -> y: 'Y array -> Panel when 'X: not null and 'Y: not null

    /// Fills between the curve and a horizontal baseline. Values can cross the baseline.
    val areaColumns: baseline: 'Y -> x: Column<'X> -> y: Column<'Y> -> Panel when 'X: not null and 'Y: not null

    /// Joins successive observations with a step that changes at the chosen end of each interval.
    val step: position: StepPosition -> x: 'X array -> y: 'Y array -> Panel when 'X: not null and 'Y: not null

    /// Joins successive observations with a step that changes at the chosen end of each interval.
    val stepColumns:
        position: StepPosition -> x: Column<'X> -> y: Column<'Y> -> Panel when 'X: not null and 'Y: not null

    /// Copies fitted values and signed residuals in observation order. Omits incomplete pairs and adds a
    /// reference at zero if any complete pair remains.
    val residuals: fitted: float array -> residuals: float array -> Panel

    /// Uses the solver's own residuals and adds a reference at zero.
    val residualsOfFit: fit: Axiotypic.Numerics.LinearAlgebra.LeastSquaresResult -> Panel

    /// Samples f once at each grid position including the endpoints. Nonfinite results leave gaps.
    val functionCurve: domain: Axiotypic.Range<float> -> sampleCount: int -> f: (float -> float) -> Panel

    /// Copies a grid of values and draws them as a surface in a box. The tensor has a row for each y and a column for each
    /// x. Positions are finite and increase. Nonfinite values are missing and leave holes.
    val surface: x: float array -> y: float array -> values: inref<ReadOnlyTensorSpan<float>> -> SurfacePanel

    /// Samples f once at each position of a grid that includes both ends of each range, for each x at the first y, then at
    /// the second y and so on. Draws the results as a surface in a box. Nonfinite results leave holes.
    val surfaceFunction:
        x: Axiotypic.Range<float> ->
        y: Axiotypic.Range<float> ->
        xCount: int ->
        yCount: int ->
        f: (float -> float -> float) ->
            SurfacePanel

    /// Compares ordered observations with distribution quantiles at midpoint probabilities.
    val qqPlot: distribution: ContinuousDistribution -> values: 'T array -> Panel when 'T: not null

    /// A Q–Q plot with an explicit policy for missing observations.
    val qqPlotColumn:
        distribution: ContinuousDistribution -> missing: MissingObservationHandling -> values: Column<'T> -> Panel
            when 'T: not null

    /// Copies the observations for a right-continuous empirical cumulative distribution.
    val ecdf: values: 'T array -> Panel when 'T: not null

    /// The share of the sample at or below each distinct value, with an explicit missing value policy.
    val ecdfColumn: missing: MissingObservationHandling -> values: Column<'T> -> Panel when 'T: not null

    /// A point for each pair of values. Copies both arrays.
    val points: x: 'X array -> y: 'Y array -> Panel when 'X: not null and 'Y: not null

    /// A point for each row of two columns.
    val pointsColumns: x: Column<'X> -> y: Column<'Y> -> Panel when 'X: not null and 'Y: not null

    /// A point for each pair of values in two series. Copies both, with their names and categories.
    val pointsSeries:
        x: IReadOnlySeries<'X> -> y: IReadOnlySeries<'Y> -> Panel when 'X :> IEquatable<'X> and 'Y :> IEquatable<'Y>

    /// A point for each pair of coordinates.
    val ofPoints:
        points: DataPoint<'T> array -> Panel
            when 'T: (new: unit -> 'T) and 'T: struct and 'T :> ValueType and 'T :> INumber<'T>

    /// A point for each record, with a function to select each position. Reads the records once. Raises
    /// ArgumentNullException for a null sequence or selector. Exceptions from the sequence or selectors propagate.
    val pointsBy: x: ('T -> 'X) -> y: ('T -> 'Y) -> rows: 'T seq -> Panel when 'X: not null and 'Y: not null

    /// A line through the pairs of values, in order. Copies both arrays.
    val line: x: 'X array -> y: 'Y array -> Panel when 'X: not null and 'Y: not null

    /// A line through the rows of two columns, in order.
    val lineColumns: x: Column<'X> -> y: Column<'Y> -> Panel when 'X: not null and 'Y: not null

    /// A line through the pairs of values in two series, in order. Copies both, with their names and categories.
    val lineSeries:
        x: IReadOnlySeries<'X> -> y: IReadOnlySeries<'Y> -> Panel when 'X :> IEquatable<'X> and 'Y :> IEquatable<'Y>

    /// A line through the records, in order, with a function to select each position. Reads the records once. Raises
    /// ArgumentNullException for a null sequence or selector. Exceptions from the sequence or selectors propagate.
    val lineBy: x: ('T -> 'X) -> y: ('T -> 'Y) -> rows: 'T seq -> Panel when 'X: not null and 'Y: not null

    /// Copies a series and counts each category.
    val counts: values: IReadOnlySeries<'T> -> Panel when 'T :> IEquatable<'T>

    /// Copies an array and counts each distinct value, in order of first appearance. Missing values fail preparation.
    val countsArray: values: 'T array -> Panel when 'T: not null

    /// Counts the levels of a column, including unused categories, with an explicit missing value policy.
    val countsColumn: missing: MissingObservationHandling -> values: Column<'T> -> Panel when 'T: not null

    /// Groups observations by the supplied edges. Missing rows fail preparation.
    val histogram: bins: Bins -> scale: HistogramScale -> values: 'T array -> Panel when 'T: not null

    /// Groups a column by exact edges, optionally omitting missing rows.
    val histogramColumn:
        bins: Bins -> scale: HistogramScale -> missing: MissingObservationHandling -> values: Column<'T> -> Panel
            when 'T: not null

    /// Copies a numeric sample for a vertical box plot with linear quartiles.
    val boxPlot: values: 'T array -> Panel when 'T: not null

    /// Draws a vertical box plot, optionally omitting missing values.
    val boxPlotColumn: missing: MissingObservationHandling -> values: Column<'T> -> Panel when 'T: not null

    /// Copies numeric observations for a box plot per category.
    val boxPlotBy: categories: 'Key array -> values: 'T array -> Panel when 'Key: not null and 'T: not null

    /// Draws a box per observed category, optionally omitting incomplete rows.
    val boxPlotByColumns:
        missing: MissingObservationHandling -> categories: Column<'Key> -> values: Column<'T> -> Panel
            when 'Key: not null and 'T: not null

    /// Copies the arrays and draws a colored cell for each pair of a column label and a row label. The color scale of the panel turns
    /// the numbers into colors, and a color bar shows what they mean. The first row is at the top, and Axis.reverse puts it at the
    /// bottom. A cell without a number has diagonal lines. Raises ArgumentException for different lengths.
    val heatMap:
        x: 'X array -> y: 'Y array -> values: 'T array -> Panel when 'X: not null and 'Y: not null and 'T: not null

    /// Draws a colored cell for each pair of a column label and a row label. A pair that no row has is a cell without a number. A
    /// row with a missing label is left out. Raises ArgumentException for different lengths.
    val heatMapColumns:
        x: Column<'X> -> y: Column<'Y> -> values: Column<'T> -> Panel
            when 'X: not null and 'Y: not null and 'T: not null

    /// Copies a matrix and draws a colored cell for each of its numbers. The tensor has a row for each y label and a column for
    /// each x label. Raises ArgumentException for another shape or a missing label.
    val heatMapOfMatrix:
        x: 'X array -> y: 'Y array -> values: inref<ReadOnlyTensorSpan<'T>> -> Panel
            when 'X: not null and 'Y: not null and 'T: not null

    /// Copies a numeric sample for a vertical violin plot with equal areas and the default density.
    /// Fewer than ten values, or equal values only, are drawn as points.
    val violin: values: 'T array -> Panel when 'T: not null

    /// Copies a numeric sample for a vertical violin plot with this scale and density.
    /// Raises ArgumentException for invalid options.
    val violinWith: options: ViolinOptions -> values: 'T array -> Panel when 'T: not null

    /// Draws a vertical violin plot, optionally omitting missing values.
    val violinColumn:
        options: ViolinOptions -> missing: MissingObservationHandling -> values: Column<'T> -> Panel when 'T: not null

    /// Copies numeric observations for a violin per category with equal areas and the default density.
    val violinBy: categories: 'Key array -> values: 'T array -> Panel when 'Key: not null and 'T: not null

    /// Copies numeric observations for a violin per category with this scale and density.
    /// Raises ArgumentException for invalid options.
    val violinByWith:
        options: ViolinOptions -> categories: 'Key array -> values: 'T array -> Panel
            when 'Key: not null and 'T: not null

    /// Draws a violin per observed category, optionally omitting incomplete rows.
    val violinByColumns:
        options: ViolinOptions ->
        missing: MissingObservationHandling ->
        categories: Column<'Key> ->
        values: Column<'T> ->
            Panel
            when 'Key: not null and 'T: not null

    /// Draws a bar from zero for each complete row. A category with two heights fails preparation.
    val bars: categories: 'T array -> heights: 'Y array -> Panel when 'T: not null and 'Y: not null

    /// Draws a bar for each complete category and height pair, retaining declared levels across gaps.
    val barsColumns: categories: Column<'T> -> heights: Column<'Y> -> Panel when 'T: not null and 'Y: not null
