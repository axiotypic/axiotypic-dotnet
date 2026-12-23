// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System.Collections.Immutable
open Axiotypic.Plot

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
