# Axiotypic.Plot.FSharp

This library composes figures from F# with pipelines over [Axiotypic.Plot](../Axiotypic.Plot/README.md).
See the [paired gallery](../../README.md) for examples of figures, statistics and SVG export in both languages.

Use the pipelines for measured columns, panels, statistics and figures. Export writes SVG. Labels use the same
single-line layout as the C# library. Paragraphs, right-to-left labels and color fonts are outside the preview.
Load only trusted fonts when supplying a text style.

The modules are `Column`, `Source`, `Bins`, `Mark`, `Axis`, `Panel`, `Plots`, `MeasuredPlot` and `Figure`. They
return the C# types, so a C# program can use the result. The Plot README shows [the same figure in both languages](../Axiotypic.Plot/README.md#compose-a-figure).

`Panel.create` takes a list, an array or a sequence of layers, and `Panel.single` takes one. F# cannot pass layers one by
one to the C# method `Panel.Create`.

`Figure.prepare` checks a figure and raises `PlotException` if it has a problem. `Figure.tryPrepare` returns a `Result`,
whose error lists every problem. The Plot README has
[an example in both languages](../Axiotypic.Plot/README.md#check-a-figure-before-drawing-it).

`Figure.tryLayout` draws a prepared figure on a page of one size, and returns a `Result` in the same way. The Plot README
has [an example in both languages](../Axiotypic.Plot/README.md#draw-a-figure).

`Column.ofArray` copies an array into a column, and `Column.ofImmutableArray` shares one. See the
[column example](../Axiotypic.Plot/README.md#hold-the-data-in-columns).

`Column.ofOptions`, `Column.ofValueOptions` and `Column.ofMasked` make columns with missing values. The Plot README has
[an example](../Axiotypic.Plot/README.md#leave-out-missing-values).

`Source.column` reads a typed column from a data frame, and `Column.ofTensor` copies a tensor with one dimension. The Plot
README has examples of [frames](../Axiotypic.Plot/README.md#take-columns-from-a-data-frame) and
[tensors](../Axiotypic.Plot/README.md#take-a-column-from-a-tensor).

## Check the units of the limits

`MeasuredPlot` takes values with F# units. Limits in another unit do not compile. Set the limits and the titles in either
order.

```fsharp
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Plot.FSharp

let times = [| 0.0<s>; 1.0<s>; 10.0<s> |]
let distances = [| 0.0<m>; 2.0<m>; 16.0<m> |]

let panel =
    MeasuredPlot.line times distances
    |> MeasuredPlot.withYLimits 0.0<m> 20.0<m>
    |> MeasuredPlot.withTitles "Time (s)" "Distance (m)"
    |> MeasuredPlot.toPanel
```

`MeasuredPlot.lineDecimal`, `pointsDecimal`, `withXLimitsDecimal` and `withYLimitsDecimal` do the same for `decimal`.

F# removes units when it compiles. The finished panel has none, so nothing checks the units of a layer that you add to it.

## Design

See the [API design](../../../docs/plotting-api.md) for the proposed calls in both languages.
