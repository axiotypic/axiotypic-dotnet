// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open Axiotypic.Plot

[<RequireQualifiedAccess>]
module Figure =
    let single (panel: Panel) : Figure = Figure.Single panel

    let withTitle (title: string) (figure: Figure) : Figure = figure.WithTitle title

    let replaceLayer (key: string) (layer: Layer) (figure: Figure) : Figure = figure.ReplaceLayer(key, layer)
