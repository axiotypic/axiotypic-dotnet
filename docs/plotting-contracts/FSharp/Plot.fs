// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# modules. Each body calls the C# signatures, to show that F# can reach them.
namespace Axiotypic.Plot.FSharp

open System
open System.Collections.Immutable
open System.Numerics.Tensors
open Axiotypic
open Axiotypic.Drawing
open Axiotypic.Numerics
open Axiotypic.Plot
open Axiotypic.Typography

module Column =
    let ofArray (values: 'T[]) : Column<'T> = Column.Copy(ReadOnlySpan<'T>(values))

    let ofImmutableArray (values: ImmutableArray<'T>) : Column<'T> = Column.Share values

    let ofTensor (values: inref<ReadOnlyTensorSpan<'T>>) : Column<'T> = Column.FromTensor &values

    let ofValueOptions (values: 'T voption[]) : Column<'T> =
        Column.FromNullable(ReadOnlySpan(Array.map ValueOption.toNullable values))

module Source =
    let ofFrame (frame: IReadOnlyDataFrame) : Source = Source.FromFrame frame

    let column<'T when 'T :> IEquatable<'T> and 'T: not null> (name: string) (source: Source) : Column<'T> =
        source.Column<'T> name

module Bins =
    let edges (edges: float[]) : Bins = Bins.Edges(ReadOnlySpan<float>(edges))

module Mark =
    let fittedLine (fit: LinearRegressionResult) (domain: Range<'T>) : Layer = Mark.FittedLine(fit, domain)

    let lineColumns (x: Column<'X>) (y: Column<'Y>) : Layer = Mark.Line(x, y)

    let histogram (bins: Bins) (scale: HistogramScale) (values: float[]) : Layer =
        Mark.Histogram(ReadOnlySpan<float>(values), bins, scale)

    let withTitle (title: string) (layer: Layer) : Layer = layer.WithTitle title

    let withKey (key: string) (layer: Layer) : Layer = layer.WithKey key

    let groupBy (column: Column<'T>) (layer: Layer) : Layer = layer.GroupBy column

    let colorBy (column: Column<'T>) (layer: Layer) : Layer = layer.ColorBy column

module Axis =
    let linear: Axis = Axis.Linear()

    let linearBetween (domain: Range<'T>) : Axis = Axis.Linear domain

    let withTitle (title: string) (axis: Axis) : Axis = axis.WithTitle title

module Panel =
    /// F# cannot pass one value to a C# parameter of type `params ReadOnlySpan<T>`, so this wraps it.
    let single (layer: Layer) : Panel = Panel.Create(ReadOnlySpan<Layer>([| layer |]))

    let add (layer: Layer) (panel: Panel) : Panel = panel.Add layer

    let withX (axis: Axis) (panel: Panel) : Panel = panel.WithX axis

    let withY (axis: Axis) (panel: Panel) : Panel = panel.WithY axis

module Plot =
    let points (x: 'X[]) (y: 'Y[]) : Panel = Plot.Points(x, y)

    let pointsColumns (x: Column<'X>) (y: Column<'Y>) : Panel = Plot.Points(x, y)

    let ofPoints (points: DataPoint<'T>[]) : Panel = Plot.Points points

    let pointsBy (x: 'T -> 'X) (y: 'T -> 'Y) (rows: 'T seq) : Panel = Plot.Points(rows, x, y)

    let line (x: 'X[]) (y: 'Y[]) : Panel = Plot.Line(x, y)

    let lineSeries (x: IReadOnlySeries<'X>) (y: IReadOnlySeries<'Y>) : Panel = Plot.Line(x, y)

    let counts (values: IReadOnlySeries<'T>) : Panel = Plot.Counts values

module Figure =
    let single (panel: Panel) : Figure = Figure.Single panel

    let facetColumns (by: Column<'T>) (shared: SharedScale) (panel: Panel) : Figure =
        Figure.FacetColumns(panel, by, shared)

    let withTitle (title: string) (figure: Figure) : Figure = figure.WithTitle title

    let prepare (figure: Figure) : PreparedFigure = figure.Prepare()

    let tryPrepare (figure: Figure) : Result<PreparedFigure, ImmutableArray<PlotDiagnostic>> =
        match figure.TryPrepare() with
        | true, NonNull prepared, _ -> Ok prepared
        | _, _, diagnostics -> Error diagnostics

    let tryLayout
        (size: SizeD)
        (style: TextStyle)
        (figure: PreparedFigure)
        : Result<PlotLayout, ImmutableArray<PlotDiagnostic>> =
        match figure.TryLayout(size, style) with
        | true, NonNull layout, _ -> Ok layout
        | _, _, diagnostics -> Error diagnostics

/// A panel that keeps its F# units until it is finished. The titles and limits stay apart until then, because setting an
/// axis on a panel replaces the axis that was there.
type MeasuredPanel<[<Measure>] 'X, [<Measure>] 'Y> =
    private { Panel: Panel; Titles: struct (string * string) voption; YLimits: struct (float<'Y> * float<'Y>) voption }

module MeasuredPlot =
    let line (x: float<'X>[]) (y: float<'Y>[]) : MeasuredPanel<'X, 'Y> =
        { Panel = Plot.line (Array.map float x) (Array.map float y); Titles = ValueNone; YLimits = ValueNone }

    let withYLimits (lower: float<'Y>) (upper: float<'Y>) (panel: MeasuredPanel<'X, 'Y>) : MeasuredPanel<'X, 'Y> =
        { panel with YLimits = ValueSome(struct (lower, upper)) }

    let withTitles (x: string) (y: string) (panel: MeasuredPanel<'X, 'Y>) : MeasuredPanel<'X, 'Y> =
        { panel with Titles = ValueSome(struct (x, y)) }

    let toPanel (panel: MeasuredPanel<'X, 'Y>) : Panel =
        let yAxis =
            match panel.YLimits with
            | ValueSome(struct (lower, upper)) -> Axis.linearBetween (Range<float>(float lower, float upper))
            | ValueNone -> Axis.linear

        match panel.Titles with
        | ValueSome(struct (x, y)) ->
            panel.Panel |> Panel.withX (Axis.linear |> Axis.withTitle x) |> Panel.withY (yAxis |> Axis.withTitle y)
        | ValueNone -> panel.Panel |> Panel.withY yAxis
