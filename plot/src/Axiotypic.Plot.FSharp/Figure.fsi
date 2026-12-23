// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic.Plot

/// Makes and changes figures. A figure never changes, so each function returns another one.
[<RequireQualifiedAccess>]
module Figure =
    /// A figure with one panel.
    val single: panel: Panel -> Figure

    /// The figure with a title.
    val withTitle: title: string -> figure: Figure -> Figure

    /// The figure with another layer in the place of the one that has a key. The new layer takes over the key, unless it
    /// has one of its own. Raises ArgumentException for a key that the figure does not have.
    val replaceLayer: key: string -> layer: Layer -> figure: Figure -> Figure
