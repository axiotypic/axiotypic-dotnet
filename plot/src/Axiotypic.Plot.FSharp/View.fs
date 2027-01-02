// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic.Drawing
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module View =
    let create (figure: PreparedFigure) : ViewState = ViewState.Create figure

    let selection (view: ViewState) : PlotItem option = Option.ofObj view.Selection

    let selectAt (layout: PlotLayout) (position: PointD) (view: ViewState) : ViewState = view.SelectAt(layout, position)

    let select (item: PlotItem option) (view: ViewState) : ViewState = view.Select(Option.toObj item)

    let pan (layout: PlotLayout) (from: PointD) (target: PointD) (view: ViewState) : ViewState =
        view.Pan(layout, from, target)

    let zoom (layout: PlotLayout) (position: PointD) (factor: float) (view: ViewState) : ViewState =
        view.Zoom(layout, position, factor)

    let apply (action: ViewAction) (view: ViewState) : ViewState = view.Apply action

    let withFigure (figure: PreparedFigure) (view: ViewState) : ViewState = view.WithFigure figure
