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

/// F# does not see the C# extension properties, so these members call them.
[<AutoOpen>]
module DiagnosticStubs =
    type PlotDiagnostic with
        member diagnostic.Label: string | null = MethodStubs.get_Label diagnostic
        member diagnostic.Text: TextDiagnostic | null = MethodStubs.get_Text diagnostic

// F# reads a module here and the real module of the same name as one. These hold what the real ones do not have yet.

module Column =
    let ofTensor (values: inref<ReadOnlyTensorSpan<'T>>) : Column<'T> = FactoryStubs.FromTensor &values

    let ofValueOptions (values: 'T voption[]) : Column<'T> =
        FactoryStubs.FromNullable(ReadOnlySpan(Array.map ValueOption.toNullable values))

module Source =
    let ofFrame (frame: IReadOnlyDataFrame) : Source = Source.FromFrame frame

    let column<'T when 'T :> IEquatable<'T> and 'T: not null> (name: string) (source: Source) : Column<'T> =
        source.Column<'T> name

module Bins =
    let edges (edges: float[]) : Bins = Bins.Edges(ReadOnlySpan<float>(edges))

module Mark =
    let histogram (bins: Bins) (scale: HistogramScale) (values: float[]) : Layer =
        FactoryStubs.Histogram(ReadOnlySpan<float>(values), bins, scale)

    let groupBy (column: Column<'T>) (layer: Layer) : Layer = layer.GroupBy column

    let colorBy (column: Column<'T>) (layer: Layer) : Layer = layer.ColorBy column

module Plot =
    let counts (values: IReadOnlySeries<'T>) : Panel = FactoryStubs.Counts values

module Figure =
    let facetColumns (by: Column<'T>) (shared: SharedScale) (panel: Panel) : Figure =
        FactoryStubs.FacetColumns(panel, by, shared)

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
