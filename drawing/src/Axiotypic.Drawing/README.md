# Axiotypic.Drawing

This library will record a 2D picture once and write it as SVG, with no native library.
The project is in development and has packaging disabled. So far it has geometry, transforms and paths. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add pictures and SVG,
in order.

## Describe a shape and where it goes

A washer is a disc with a hole. The even-odd rule makes the inner circle a hole.

```csharp
using Axiotypic.Drawing;

static Path2D Washer(PointD center, double outer, double inner)
{
    var builder = new PathBuilder(FillRule.EvenOdd);
    builder.AddEllipse(center, outer, outer);
    builder.AddEllipse(center, inner, inner);
    return builder.Build();
}

var path = Washer(new PointD(0, 0), 10, 4);
var bounds = path.Bounds; // x -10, y -10, width 20, height 20

// Turn it a quarter clockwise, then move it.
var place = Affine2D.RotationDegrees(90).Then(Affine2D.Translation(50, 20));
var start = place.Transform(path.Points[0]); // the rightmost point, (10, 0), lands at (50, 30)
```

```fsharp
open Axiotypic.Drawing

let washer (center: PointD) (outer: float) (inner: float) =
    let builder = PathBuilder FillRule.EvenOdd
    builder.AddEllipse(center, outer, outer)
    builder.AddEllipse(center, inner, inner)
    builder.Build()

let path = washer (PointD(0., 0.)) 10. 4.
let bounds = path.Bounds // x -10, y -10, width 20, height 20

// Turn it a quarter clockwise, then move it.
let place = Affine2D.RotationDegrees(90.).Then(Affine2D.Translation(50., 20.))
let start = place.Transform path.Points[0] // the rightmost point, (10, 0), lands at (50, 30)
```

## What to know

- **Coordinates.** X grows to the right and Y grows downward. Every number must be finite. Arithmetic on points,
  vectors and transforms throws an `OverflowException` if a coordinate or component is too large for a double.
  `VectorD.Length` returns infinity instead.
- **Points and vectors.** A `PointD` is a position and a `VectorD` is a distance to move. Subtracting two points gives a
  vector. A translation moves a point and leaves a vector unchanged.
- **Rectangles.** `RectD` takes x, y, width and height, and rejects negative lengths. `RectD.FromCorners` takes two
  opposite corners in any order.
- **Transforms.** `first.Then(second)` applies `first`, then `second`. In C#, start from `Affine2D.Identity`, because
  `default(Affine2D)` moves every point to the origin. `TryInvert` returns `false` for that one.
- **Paths.** Start each contour with `MoveTo`, even after `Close`. A path never changes once it is built.
- **Bounds.** `Path2D.Bounds` measures the curves, not their control points. It has no value for an empty path, and it
  leaves out the width of a stroke.

See the [drawing design](../../../docs/drawing.md) for the proposed API and its scope.

Drawing references no other Axiotypic library. A later `Axiotypic.Drawing.Text` library will record text from
[Typography](../../../typography/src/Axiotypic.Typography/README.md) in a picture.
