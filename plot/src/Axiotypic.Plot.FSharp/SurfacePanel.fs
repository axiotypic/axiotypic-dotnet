// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic.Drawing
open Axiotypic.Plot

[<RequireQualifiedAccess>]
module SurfacePanel =
    let withX (axis: Axis) (panel: SurfacePanel) : SurfacePanel = panel.WithX axis

    let withY (axis: Axis) (panel: SurfacePanel) : SurfacePanel = panel.WithY axis

    let withZ (axis: Axis) (panel: SurfacePanel) : SurfacePanel = panel.WithZ axis

    let withView (turn: float) (elevation: float) (panel: SurfacePanel) : SurfacePanel = panel.WithView(turn, elevation)

    let withColor (color: Rgba32) (panel: SurfacePanel) : SurfacePanel = panel.WithColor color
