// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// The F# modules. Each body calls the C# signatures, to show that F# can reach them.
namespace Axiotypic.Plot.FSharp

open System
open Axiotypic.Numerics
open Axiotypic.Plot
open Axiotypic.Typography

/// F# does not see the C# extension properties, so these members call them.
[<AutoOpen>]
module DiagnosticStubs =
    type PlotDiagnostic with
        member diagnostic.Label: string | null = MethodStubs.get_Label diagnostic
        member diagnostic.Text: TextDiagnostic | null = MethodStubs.get_Text diagnostic

// F# reads a module here and the real module of the same name as one. These hold what the real ones do not have yet.

module Column =
    let ofValueOptions (values: 'T voption[]) : Column<'T> =
        FactoryStubs.FromNullable(ReadOnlySpan(Array.map ValueOption.toNullable values))

module Bins =
    let edges (edges: float[]) : Bins = Bins.Edges(ReadOnlySpan<float>(edges))

module Mark =
    let histogram (bins: Bins) (scale: HistogramScale) (values: float[]) : Layer =
        FactoryStubs.Histogram(ReadOnlySpan<float>(values), bins, scale)

    let groupBy (column: Column<'T>) (layer: Layer) : Layer = layer.GroupBy column

    let colorBy (column: Column<'T>) (layer: Layer) : Layer = layer.ColorBy column

module Plot =
    let counts (values: IReadOnlySeries<'T>) : Panel = FactoryStubs.Counts values

module Figure =
    let facetColumns (by: Column<'T>) (shared: SharedScale) (panel: Panel) : Figure =
        FactoryStubs.FacetColumns(panel, by, shared)
