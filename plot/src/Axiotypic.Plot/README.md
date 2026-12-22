# Axiotypic.Plot

This library will compose statistical figures from [Numerics](../../../numerics/src/Axiotypic.Numerics/README.md)
data and write them as SVG.
The project is in development and has packaging disabled. It has no public API yet. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add one, in order.

See the [plotting plan](../../../docs/plotting-plan.md) for the scope and the
[API design](../../../docs/plotting-api.md) for the proposed C# and F# calls.

The `Plot` type will share its name with its namespace. C# code inside another `Axiotypic` namespace, such as
`Axiotypic.Learning`, should put `using Axiotypic.Plot;` after its namespace declaration. Otherwise `Plot` means the
namespace there.

Plot will draw with [Drawing](../../../drawing/src/Axiotypic.Drawing/README.md) and measure labels with
[Typography](../../../typography/src/Axiotypic.Typography/README.md). F# callers will be able to add
[Axiotypic.Plot.FSharp](../Axiotypic.Plot.FSharp/README.md). C# callers need no F# runtime.
