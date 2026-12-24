# Axiotypic.Plot.FSharp

This library composes figures from F# with pipelines over [Axiotypic.Plot](../Axiotypic.Plot/README.md).
The project is in development and has packaging disabled. It can draw points, lines and axes, but no text yet. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add the rest, in order.

The modules are `Column`, `Mark`, `Axis`, `Panel`, `Plot` and `Figure`. They return the C# types, so a C# program can use
the result. The Plot README shows [the same figure in both languages](../Axiotypic.Plot/README.md#compose-a-figure).

`Panel.create` takes a list, an array or a sequence of layers, and `Panel.single` takes one. F# cannot pass layers one by
one to the C# method `Panel.Create`.

`Figure.prepare` checks a figure and raises `PlotException` if it has a problem. `Figure.tryPrepare` returns a `Result`,
whose error lists every problem. The Plot README has
[an example in both languages](../Axiotypic.Plot/README.md#check-a-figure-before-drawing-it).

`Figure.tryLayout` draws a prepared figure on a page of one size, and returns a `Result` in the same way. The Plot README
has [an example in both languages](../Axiotypic.Plot/README.md#draw-a-figure).

`Plot.counts`, `Plot.bars` and `Mark.histogram` draw bars. The Plot README has examples for
[categories](../Axiotypic.Plot/README.md#compare-categories) and for
[histograms](../Axiotypic.Plot/README.md#draw-a-histogram).

`Column.ofArray` copies an array into a column, and `Column.ofImmutableArray` shares one. See the
[column example](../Axiotypic.Plot/README.md#hold-the-data-in-columns).

See the [API design](../../../docs/plotting-api.md) for the proposed calls in both languages.
