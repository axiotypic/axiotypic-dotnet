// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open System.Collections.Immutable
open System.Globalization
open System.Threading
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Typography

[<RequireQualifiedAccess>]
module Figure =
    let single (panel: Panel) : Figure = Figure.Single panel

    let ofSurface (panel: SurfacePanel) : Figure = Figure.Single panel

    let grid (rows: int) (columns: int) (cells: Panel option seq) : Figure =
        ArgumentNullException.ThrowIfNull(cells, nameof cells)
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1, nameof rows)
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1, nameof columns)
        // One excess cell lets Figure.Grid report the error without exhausting a lazy sequence.
        let limit = int (min (int64 Int32.MaxValue) (int64 rows * int64 columns + 1L))
        let panels = cells |> Seq.truncate limit |> Seq.map Option.toObj |> Seq.toArray
        Figure.Grid(rows, columns, ReadOnlySpan<Panel | null>(panels))

    let withSharedX (sharing: AxisSharing) (figure: Figure) : Figure = figure.WithSharedX sharing

    let withSharedY (sharing: AxisSharing) (figure: Figure) : Figure = figure.WithSharedY sharing

    let withSharedLegend (shared: bool) (figure: Figure) : Figure = figure.WithSharedLegend shared

    let withSharedColorScale (shared: bool) (figure: Figure) : Figure = figure.WithSharedColorScale shared

    let withTitle (title: string) (figure: Figure) : Figure = figure.WithTitle title

    let replaceLayer (key: string) (layer: Layer) (figure: Figure) : Figure = figure.ReplaceLayer(key, layer)

    let replaceLayerIn (panelKey: string) (key: string) (layer: Layer) (figure: Figure) : Figure =
        figure.ReplaceLayer(panelKey, key, layer)

    let prepare (figure: Figure) : PreparedFigure = figure.Prepare()

    let tryPrepare (figure: Figure) : Result<PreparedFigure, ImmutableArray<PlotDiagnostic>> =
        match figure.TryPrepare() with
        | true, NonNull prepared, _ -> Ok prepared
        | _, _, diagnostics -> Error diagnostics

    let prepareWith (cancellationToken: CancellationToken) (figure: Figure) : PreparedFigure =
        figure.Prepare cancellationToken

    let tryPrepareWith
        (cancellationToken: CancellationToken)
        (figure: Figure)
        : Result<PreparedFigure, ImmutableArray<PlotDiagnostic>> =
        match figure.TryPrepare cancellationToken with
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

    let tryLayoutWith
        (size: SizeD)
        (style: TextStyle)
        (culture: CultureInfo)
        (cancellationToken: CancellationToken)
        (figure: PreparedFigure)
        : Result<PlotLayout, ImmutableArray<PlotDiagnostic>> =
        match figure.TryLayout(size, style, culture, cancellationToken) with
        | true, NonNull layout, _ -> Ok layout
        | _, _, diagnostics -> Error diagnostics

    let withDescription (description: string) (figure: Figure) : Figure = figure.WithDescription description

    let withTheme (theme: PlotTheme) (figure: Figure) : Figure = figure.WithTheme theme

    let withBackground (color: Rgba32) (figure: Figure) : Figure = figure.WithBackground color

    let withLegend (show: bool) (figure: Figure) : Figure = figure.WithLegend show

    let withLegendPlacement (placement: LegendPlacement) (figure: Figure) : Figure =
        figure.WithLegendPlacement placement
