// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.Statistics.Distributions
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Plots =
    let area (baseline: 'Y) (x: 'X array) (y: 'Y array) : Panel = Plots.Area(x, y, baseline)

    let areaColumns (baseline: 'Y) (x: Column<'X>) (y: Column<'Y>) : Panel = Plots.Area(x, y, baseline)

    let step (position: StepPosition) (x: 'X array) (y: 'Y array) : Panel = Plots.Step(x, y, position)

    let stepColumns (position: StepPosition) (x: Column<'X>) (y: Column<'Y>) : Panel = Plots.Step(x, y, position)

    let residuals (fitted: float array) (residuals: float array) : Panel =
        System.ArgumentNullException.ThrowIfNull(fitted, nameof fitted)
        System.ArgumentNullException.ThrowIfNull(residuals, nameof residuals)
        Plots.Residuals(System.ReadOnlySpan<float>(fitted), System.ReadOnlySpan<float>(residuals))

    let residualsOfFit (fit: Axiotypic.Numerics.LinearAlgebra.LeastSquaresResult) : Panel = Plots.Residuals fit

    let functionCurve (domain: Axiotypic.Range<float>) (sampleCount: int) (f: float -> float) : Panel =
        System.ArgumentNullException.ThrowIfNull(f, nameof f)
        Plots.Function(System.Func<float, float>(f), domain, sampleCount)

    let surface (x: float array) (y: float array) (values: inref<ReadOnlyTensorSpan<float>>) : SurfacePanel =
        Plots.Surface(x, y, &values)

    let surfaceFunction
        (x: Axiotypic.Range<float>)
        (y: Axiotypic.Range<float>)
        (xCount: int)
        (yCount: int)
        (f: float -> float -> float)
        : SurfacePanel =
        System.ArgumentNullException.ThrowIfNull(f, nameof f)
        Plots.Surface(System.Func<float, float, float>(f), x, y, xCount, yCount)

    let qqPlot (distribution: ContinuousDistribution) (values: 'T array) : Panel = Plots.QqPlot(values, distribution)

    let qqPlotColumn
        (distribution: ContinuousDistribution)
        (missing: MissingObservationHandling)
        (values: Column<'T>)
        : Panel =
        Plots.QqPlot(values, distribution, missing)

    let ecdf (values: 'T array) : Panel = Plots.Ecdf<'T>(values)

    let ecdfColumn (missing: MissingObservationHandling) (values: Column<'T>) : Panel = Plots.Ecdf(values, missing)

    let points (x: 'X array) (y: 'Y array) : Panel = Plots.Points(x, y)

    let pointsColumns (x: Column<'X>) (y: Column<'Y>) : Panel = Plots.Points(x, y)

    let pointsSeries (x: IReadOnlySeries<'X>) (y: IReadOnlySeries<'Y>) : Panel = Plots.Points(x, y)

    let ofPoints (points: DataPoint<'T> array) : Panel = Plots.Points points

    let pointsBy (x: 'T -> 'X) (y: 'T -> 'Y) (rows: 'T seq) : Panel =
        // The delegates passed to C# are non-null even when the functions they wrap are null.
        ArgumentNullException.ThrowIfNull(x, nameof x)
        ArgumentNullException.ThrowIfNull(y, nameof y)
        Plots.Points(rows, x, y)

    let line (x: 'X array) (y: 'Y array) : Panel = Plots.Line(x, y)

    let lineColumns (x: Column<'X>) (y: Column<'Y>) : Panel = Plots.Line(x, y)

    let lineSeries (x: IReadOnlySeries<'X>) (y: IReadOnlySeries<'Y>) : Panel = Plots.Line(x, y)

    let lineBy (x: 'T -> 'X) (y: 'T -> 'Y) (rows: 'T seq) : Panel =
        ArgumentNullException.ThrowIfNull(x, nameof x)
        ArgumentNullException.ThrowIfNull(y, nameof y)
        Plots.Line(rows, x, y)

    let counts (values: IReadOnlySeries<'T>) : Panel = Plots.Counts values

    let countsArray (values: 'T array) : Panel = Plots.Counts<'T>(values)

    let countsColumn (missing: MissingObservationHandling) (values: Column<'T>) : Panel = Plots.Counts(values, missing)

    let histogram (bins: Bins) (scale: HistogramScale) (values: 'T array) : Panel = Plots.Histogram(values, bins, scale)

    let histogramColumn
        (bins: Bins)
        (scale: HistogramScale)
        (missing: MissingObservationHandling)
        (values: Column<'T>)
        : Panel =
        Plots.Histogram(values, bins, scale, missing)

    let boxPlot (values: 'T array) : Panel = Plots.BoxPlot values

    let boxPlotColumn (missing: MissingObservationHandling) (values: Column<'T>) : Panel =
        Plots.BoxPlot(values, missing)

    let boxPlotBy (categories: 'Key array) (values: 'T array) : Panel = Plots.BoxPlot(categories, values)

    let boxPlotByColumns (missing: MissingObservationHandling) (categories: Column<'Key>) (values: Column<'T>) : Panel =
        Plots.BoxPlot(categories, values, missing)

    let heatMap (x: 'X array) (y: 'Y array) (values: 'T array) : Panel = Plots.HeatMap<'X, 'Y, 'T>(x, y, values)

    let heatMapColumns (x: Column<'X>) (y: Column<'Y>) (values: Column<'T>) : Panel = Plots.HeatMap(x, y, values)

    let heatMapOfMatrix (x: 'X array) (y: 'Y array) (values: inref<ReadOnlyTensorSpan<'T>>) : Panel =
        Plots.HeatMap(x, y, &values)

    let violin (values: 'T array) : Panel = Plots.Violin values

    let violinWith (options: ViolinOptions) (values: 'T array) : Panel = Plots.Violin(values, options)

    let violinColumn (options: ViolinOptions) (missing: MissingObservationHandling) (values: Column<'T>) : Panel =
        Plots.Violin(values, missing, options)

    let violinBy (categories: 'Key array) (values: 'T array) : Panel = Plots.Violin(categories, values)

    let violinByWith (options: ViolinOptions) (categories: 'Key array) (values: 'T array) : Panel =
        Plots.Violin(categories, values, options)

    let violinByColumns
        (options: ViolinOptions)
        (missing: MissingObservationHandling)
        (categories: Column<'Key>)
        (values: Column<'T>)
        : Panel =
        Plots.Violin(categories, values, missing, options)

    let bars (categories: 'T array) (heights: 'Y array) : Panel = Plots.Bars(categories, heights)

    let barsColumns (categories: Column<'T>) (heights: Column<'Y>) : Panel = Plots.Bars(categories, heights)
