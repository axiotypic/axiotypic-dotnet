// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic.Drawing
open Axiotypic.Plot

/// Changes surfaces. Make one with Plots.surface or Plots.surfaceFunction. A surface never changes, so each function returns
/// another one.
[<RequireQualifiedAccess>]
module SurfacePanel =
    /// The surface with this axis for the first input. Its limits are the first and the last position unless you fix them.
    val withX: axis: Axis -> panel: SurfacePanel -> SurfacePanel

    /// The surface with this axis for the second input. Its limits are the first and the last position unless you fix them.
    val withY: axis: Axis -> panel: SurfacePanel -> SurfacePanel

    /// The surface with this vertical axis for the values. Fixed limits cut the surface where it leaves them.
    val withZ: axis: Axis -> panel: SurfacePanel -> SurfacePanel

    /// The surface seen from another direction. The turn is clockwise seen from above, and the elevation is the height of the
    /// eye above the floor. Both are in degrees and are 30 by default. Raises ArgumentOutOfRangeException for a turn that is
    /// not finite, or an elevation below 0 or not below 90.
    val withView: turn: float -> elevation: float -> panel: SurfacePanel -> SurfacePanel

    /// The surface in this color, with lines in a darker shade. Raises ArgumentException for a color that is not opaque.
    val withColor: color: Rgba32 -> panel: SurfacePanel -> SurfacePanel
