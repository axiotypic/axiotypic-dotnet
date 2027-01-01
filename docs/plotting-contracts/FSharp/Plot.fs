// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# modules. Each body calls the C# signatures, to show that F# can reach them.
namespace Axiotypic.Plot.FSharp

open System
open System.Numerics.Tensors
open Axiotypic
open Axiotypic.Drawing
open Axiotypic.Plot

// F# reads a module here and the real module of the same name as one. These hold what the real ones do not have yet.

module Mark =
    let groupBy (column: Column<'T>) (layer: Layer) : Layer = layer.GroupBy column

    let colorBy (column: Column<'T>) (layer: Layer) : Layer = layer.ColorBy column

module Figure =
    let facetColumns (by: Column<'T>) (shared: SharedScale) (panel: Panel) : Figure =
        FactoryStubs.FacetColumns(panel, by, shared)

    let ofSurface (panel: SurfacePanel) : Figure = FactoryStubs.Single panel

module Plots =
    let surface (x: float[]) (y: float[]) (values: inref<ReadOnlyTensorSpan<float>>) : SurfacePanel =
        FactoryStubs.Surface(x, y, &values)

    let surfaceFunction
        (x: Range<float>)
        (y: Range<float>)
        (xCount: int)
        (yCount: int)
        (f: float -> float -> float)
        : SurfacePanel =
        FactoryStubs.Surface(Func<float, float, float>(f), x, y, xCount, yCount)

module SurfacePanel =
    let withX (axis: Axis) (panel: SurfacePanel) : SurfacePanel = panel.WithX axis

    let withY (axis: Axis) (panel: SurfacePanel) : SurfacePanel = panel.WithY axis

    let withZ (axis: Axis) (panel: SurfacePanel) : SurfacePanel = panel.WithZ axis

    let withView (turn: float) (elevation: float) (panel: SurfacePanel) : SurfacePanel = panel.WithView(turn, elevation)

    let withAutomaticFloorLines (panel: SurfacePanel) : SurfacePanel = panel.WithFloorLines()

    let withFloorLines (levels: float[]) (panel: SurfacePanel) : SurfacePanel = panel.WithFloorLines levels

    let withColor (color: Rgba32) (panel: SurfacePanel) : SurfacePanel = panel.WithColor color
