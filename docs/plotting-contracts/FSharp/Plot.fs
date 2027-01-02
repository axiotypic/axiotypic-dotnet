// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# modules. Each body calls the C# signatures, to show that F# can reach them.
namespace Axiotypic.Plot.FSharp

open Axiotypic.Plot

// F# reads a module here and the real module of the same name as one. These hold what the real ones do not have yet.

module Mark =
    let groupBy (column: Column<'T>) (layer: Layer) : Layer = layer.GroupBy column

    let colorBy (column: Column<'T>) (layer: Layer) : Layer = layer.ColorBy column

module Figure =
    let facetColumns (by: Column<'T>) (shared: SharedScale) (panel: Panel) : Figure =
        FactoryStubs.FacetColumns(panel, by, shared)

module SurfacePanel =
    let withAutomaticFloorLines (panel: SurfacePanel) : SurfacePanel = panel.WithFloorLines()

    let withFloorLines (levels: float[]) (panel: SurfacePanel) : SurfacePanel = panel.WithFloorLines levels
