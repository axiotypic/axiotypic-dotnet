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

    /// The figure with a title.
    val withTitle: title: string -> figure: Figure -> Figure

    /// The figure with another layer in the place of the one that has a key. The new layer takes over the key, unless it
    /// has one of its own. Raises ArgumentException for a key that the figure does not have.
    val replaceLayer: key: string -> layer: Layer -> figure: Figure -> Figure

    /// Checks the figure and works out its limits and tables. Raises PlotException, which lists every problem found.
    val prepare: figure: Figure -> PreparedFigure

    /// Checks the figure as prepare does. The error holds every problem found.
    val tryPrepare: figure: Figure -> Result<PreparedFigure, ImmutableArray<PlotDiagnostic>>

    /// Chooses the ticks and margins for a page and draws the figure on it, as the Layout method does. The error lists each
    /// title that does not fit and each axis that is too short.
    val tryLayout:
        size: SizeD -> style: TextStyle -> figure: PreparedFigure -> Result<PlotLayout, ImmutableArray<PlotDiagnostic>>

    /// Sets the description for screen readers.
    val withDescription: description: string -> figure: Figure -> Figure

    /// Changes the colors without changing the data.
    val withTheme: theme: PlotTheme -> figure: Figure -> Figure
