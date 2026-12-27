// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Collections.Immutable
open Axiotypic.Drawing
open Axiotypic.Plot
open Axiotypic.Typography

[<RequireQualifiedAccess>]
module Figure =
    let single (panel: Panel) : Figure = Figure.Single panel

    let withTitle (title: string) (figure: Figure) : Figure = figure.WithTitle title

    let replaceLayer (key: string) (layer: Layer) (figure: Figure) : Figure = figure.ReplaceLayer(key, layer)

    let prepare (figure: Figure) : PreparedFigure = figure.Prepare()

    let tryPrepare (figure: Figure) : Result<PreparedFigure, ImmutableArray<PlotDiagnostic>> =
        match figure.TryPrepare() with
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

    let withDescription (description: string) (figure: Figure) : Figure = figure.WithDescription description

    let withTheme (theme: PlotTheme) (figure: Figure) : Figure = figure.WithTheme theme
