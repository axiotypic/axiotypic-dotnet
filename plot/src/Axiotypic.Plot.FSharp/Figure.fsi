// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Collections.Immutable
open System.Globalization
open System.Threading
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Typography

/// Makes and changes figures. A figure never changes, so each function returns another one.
[<RequireQualifiedAccess>]
module Figure =
    /// A figure with one panel.
    val single: panel: Panel -> Figure

    /// A figure that draws one surface. Its table has the key "surface".
    val ofSurface: panel: SurfacePanel -> Figure

    /// Equal cells in row order with eight units between cells. None and omitted trailing cells leave blanks.
    /// Both dimensions must be positive and at least one panel must be present.
    /// An oversized sequence is rejected as soon as the first excess cell is read.
    val grid: rows: int -> columns: int -> cells: Panel option seq -> Figure

    /// Shares horizontal limits, ticks and margins across each group of panels.
    val withSharedX: sharing: AxisSharing -> figure: Figure -> Figure

    /// Shares vertical limits, ticks and margins across each group of panels.
    val withSharedY: sharing: AxisSharing -> figure: Figure -> Figure

    /// Uses one legend for the grid. Set false to restore per-panel legends.
    val withSharedLegend: shared: bool -> figure: Figure -> Figure

    /// Uses one color scale and one color bar for the grid, so a number has the same color in every panel. Set false to
    /// restore per-panel scales. Preparation reports panels whose scales disagree.
    val withSharedColorScale: shared: bool -> figure: Figure -> Figure

    /// The figure with a title.
    val withTitle: title: string -> figure: Figure -> Figure

    /// The figure with another layer in the place of the one that has a key. The new layer takes over the key, unless it
    /// has one of its own. Raises ArgumentException for an unknown or ambiguous key.
    val replaceLayer: key: string -> layer: Layer -> figure: Figure -> Figure

    /// Replaces a layer in the named panel, even when another panel uses the same layer key.
    val replaceLayerIn: panelKey: string -> key: string -> layer: Layer -> figure: Figure -> Figure

    /// Checks the figure and calculates its limits and tables. If it raises PlotException, read Diagnostics
    /// for the full list of problems. The message lists up to ten.
    val prepare: figure: Figure -> PreparedFigure

    /// Checks the figure as prepare does. The error holds every problem found.
    val tryPrepare: figure: Figure -> Result<PreparedFigure, ImmutableArray<PlotDiagnostic>>

    /// Checks the figure as prepare does, with cancellation. Raises OperationCanceledException with the given token.
    /// Cancellation comes before the problems of the figure. For the full list, use CancellationToken.None.
    val prepareWith: cancellationToken: CancellationToken -> figure: Figure -> PreparedFigure

    /// Checks the figure as prepareWith does. The error holds every problem found. Cancellation raises
    /// OperationCanceledException and never gives an Error.
    val tryPrepareWith:
        cancellationToken: CancellationToken -> figure: Figure -> Result<PreparedFigure, ImmutableArray<PlotDiagnostic>>

    /// Draws the figure with invariant tick labels. Errors describe unsupported text and space constraints.
    /// On success, PlotLayout.Diagnostics lists any warnings.
    val tryLayout:
        size: SizeD -> style: TextStyle -> figure: PreparedFigure -> Result<PlotLayout, ImmutableArray<PlotDiagnostic>>

    /// Draws the figure as tryLayout does, with numeric and UTC tick labels in the given culture and with cancellation.
    /// On success, PlotLayout.Diagnostics lists any warnings. Cancellation raises OperationCanceledException with the
    /// given token and never gives an Error, even on a page that is too small.
    val tryLayoutWith:
        size: SizeD ->
        style: TextStyle ->
        culture: CultureInfo ->
        cancellationToken: CancellationToken ->
        figure: PreparedFigure ->
            Result<PlotLayout, ImmutableArray<PlotDiagnostic>>

    /// Sets the description for screen readers.
    val withDescription: description: string -> figure: Figure -> Figure

    /// Changes the colors without changing the data.
    val withTheme: theme: PlotTheme -> figure: Figure -> Figure

    /// The figure on a page of this color. Colors.Transparent leaves the page unpainted, in SVG and in a bitmap. The theme
    /// still chooses the color of the text, the axes and each series.
    val withBackground: color: Rgba32 -> figure: Figure -> Figure

    /// Whether to draw the legends. Set false to hide them and keep the titles of the layers, when the app draws a legend of
    /// its own.
    val withLegend: show: bool -> figure: Figure -> Figure

    /// Puts the legends below the plot areas, which is the default, or to the right of them. A shared legend goes on that
    /// side of the grid.
    val withLegendPlacement: placement: LegendPlacement -> figure: Figure -> Figure
