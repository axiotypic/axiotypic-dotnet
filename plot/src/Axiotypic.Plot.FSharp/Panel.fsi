// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic.Plot

/// Makes and changes panels. A panel never changes, so each function returns another one.
[<RequireQualifiedAccess>]
module Panel =
    /// A panel with layers in paint order. Raises ArgumentException for a key that two layers have.
    val create: layers: Layer seq -> Panel

    /// A panel with one layer.
    val single: layer: Layer -> Panel

    /// The panel with one more layer on top. Raises ArgumentException for a key that the panel already has.
    val add: layer: Layer -> panel: Panel -> Panel

    /// The panel with another layer in the place of the one that has a key. The new layer takes over the key, unless it
    /// has one of its own. Raises ArgumentException for a key that the panel does not have.
    val replaceLayer: key: string -> layer: Layer -> panel: Panel -> Panel

    /// The panel with this horizontal axis in place of any earlier one.
    val withX: axis: Axis -> panel: Panel -> Panel

    /// The panel with this vertical axis in place of any earlier one.
    val withY: axis: Axis -> panel: Panel -> Panel

    /// The panel with this scale for the color values of its layers. The default is ColorScale.lowToHigh.
    val withColorScale: scale: ColorScale -> panel: Panel -> Panel

    /// Chooses how the panel arranges bars and counts. Other layers keep their positions.
    val withBarLayout: layout: BarLayout -> panel: Panel -> Panel

    /// Gives one unit of each axis the same length on the page. The plot area becomes narrower or lower and keeps its limits.
    /// Both axes must be linear. Pass false to let each axis fill the space again, which is the default.
    val withEqualUnits: equal: bool -> panel: Panel -> Panel
