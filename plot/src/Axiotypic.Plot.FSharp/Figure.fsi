// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Collections.Immutable
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Typography

/// Makes and changes figures. A figure never changes, so each function returns another one.
[<RequireQualifiedAccess>]
module Figure =
    /// A figure with one panel.
    val single: panel: Panel -> Figure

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

    /// Puts each legend below its plot area or to the right of it. A shared legend goes below or to the right of the grid.
    /// Raises ArgumentOutOfRangeException for an unknown position.
    val withLegendPosition: position: LegendPosition -> figure: Figure -> Figure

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

    /// Draws the figure with invariant tick labels. Errors describe unsupported text and space constraints.
    /// On success, PlotLayout.Diagnostics lists any warnings.
    val tryLayout:
        size: SizeD -> style: TextStyle -> figure: PreparedFigure -> Result<PlotLayout, ImmutableArray<PlotDiagnostic>>

    /// Sets the description for screen readers.
    val withDescription: description: string -> figure: Figure -> Figure

    /// Changes the colors without changing the data.
    val withTheme: theme: PlotTheme -> figure: Figure -> Figure
