# Axiotypic.Plot.FSharp

This library will compose figures from F# with pipelines over [Axiotypic.Plot](../Axiotypic.Plot/README.md).
The project is in development and has packaging disabled. It cannot draw a figure yet. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add one, in order.

`Column.ofArray` copies an array into a column, and `Column.ofImmutableArray` shares one. See the
[column example](../Axiotypic.Plot/README.md#hold-the-data-in-columns).

See the [API design](../../../docs/plotting-api.md) for the proposed calls in both languages.
