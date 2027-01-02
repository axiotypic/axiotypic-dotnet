// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic.Drawing
open Axiotypic.Plot

/// Selects points and bins, and pans and zooms, in one view of a prepared figure. A view never changes, so each function
/// returns another one. Lay out view.VisibleFigure to draw it. ViewState describes the rules.
[<RequireQualifiedAccess>]
module View =
    /// A view of a figure with nothing selected. Several views of one figure do not affect each other.
    val create: figure: PreparedFigure -> ViewState

    /// The selected item, or None.
    val selection: view: ViewState -> PlotItem option

    /// Selects the best match at a position on the page, or clears the selection on a miss.
    val selectAt: layout: PlotLayout -> position: PointD -> view: ViewState -> ViewState

    /// Selects an item of the same prepared figure, or clears the selection with None.
    val select: item: PlotItem option -> view: ViewState -> ViewState

    /// Moves the contents of the panel under the first position along with the pointer.
    val pan: layout: PlotLayout -> from: PointD -> target: PointD -> view: ViewState -> ViewState

    /// Draws the contents of a panel a number of times as large, and keeps the value at the position in place.
    val zoom: layout: PlotLayout -> position: PointD -> factor: float -> view: ViewState -> ViewState

    /// Does what a key or a button asks for. It needs no layout.
    val apply: action: ViewAction -> view: ViewState -> ViewState

    /// Shows another figure. The selection stays only if its layer has the same values, and a range only if its axis has the
    /// same kind and limits.
    val withFigure: figure: PreparedFigure -> view: ViewState -> ViewState
