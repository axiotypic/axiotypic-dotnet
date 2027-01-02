// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.FSharp

open System
open Axiotypic.Plot

// F# cannot pass loose arguments to a C# parameter of type `params ReadOnlySpan<T>`, so this module makes the span.
[<RequireQualifiedAccess>]
module Panel =
    let create (layers: Layer seq) : Panel =
        ArgumentNullException.ThrowIfNull(layers, nameof layers)
        Panel.Create(ReadOnlySpan<Layer>(Seq.toArray layers))

    let single (layer: Layer) : Panel =
        ArgumentNullException.ThrowIfNull(layer, nameof layer)
        Panel.Create(ReadOnlySpan<Layer>([| layer |]))

    let add (layer: Layer) (panel: Panel) : Panel = panel.Add layer

    let replaceLayer (key: string) (layer: Layer) (panel: Panel) : Panel = panel.ReplaceLayer(key, layer)

    let withX (axis: Axis) (panel: Panel) : Panel = panel.WithX axis

    let withY (axis: Axis) (panel: Panel) : Panel = panel.WithY axis

    let withColorScale (scale: ColorScale) (panel: Panel) : Panel = panel.WithColorScale scale

    let withBarLayout (layout: BarLayout) (panel: Panel) : Panel = panel.WithBarLayout layout

    let withEqualUnits (equal: bool) (panel: Panel) : Panel = panel.WithEqualUnits equal
