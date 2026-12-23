# Axiotypic.Drawing

This library records a 2D picture once and writes it as SVG, with no native library.
The project is in development and has packaging disabled. It cannot draw text yet. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add it, in order.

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

## Record a picture

Draw three bars with a marker on each. Then place the picture twice, once whole and once enlarged with only its left
part showing.

```csharp
using Axiotypic.Drawing;

RectD[] bars = [new(10, 40, 20, 50), new(30, 20, 20, 70), new(50, 60, 20, 30)];
PointD[] ends = [new(20, 40), new(40, 20), new(60, 60)];

var disc = new PathBuilder();
disc.AddEllipse(new PointD(0, 0), 3, 3);
var outline = new Pen(Colors.Black, 1) { Join = LineJoin.Round };

var builder = new PictureBuilder(new SizeD(80, 100));
builder.FillRectangles(bars, Colors.SteelBlue);
builder.DrawSymbols(disc.Build(), ends, Colors.White, outline);
builder.DrawLine(new PointD(5, 90), new PointD(75, 90), new Pen(Colors.Black, 2));
var chart = builder.Build();

var page = new PictureBuilder(new SizeD(260, 200));
page.DrawPicture(chart, Affine2D.Identity);
page.DrawPicture(chart, Affine2D.Scaling(2).Then(Affine2D.Translation(100, 0)), new RectD(0, 0, 50, 100));
var ink = page.Build().InkBounds; // x 4, y 16.5, width 196, height 165.5
```

```fsharp
open Axiotypic.Drawing

let bars = [| RectD(10., 40., 20., 50.); RectD(30., 20., 20., 70.); RectD(50., 60., 20., 30.) |]
let ends = [| PointD(20., 40.); PointD(40., 20.); PointD(60., 60.) |]

let disc = PathBuilder()
disc.AddEllipse(PointD(0., 0.), 3., 3.)
let outline = Pen(Colors.Black, 1., Join = LineJoin.Round)

let builder = PictureBuilder(SizeD(80., 100.))
builder.FillRectangles(bars, Colors.SteelBlue)
builder.DrawSymbols(disc.Build(), ends, Colors.White, outline)
builder.DrawLine(PointD(5., 90.), PointD(75., 90.), Pen(Colors.Black, 2.))
let chart = builder.Build()

let page = PictureBuilder(SizeD(260., 200.))
page.DrawPicture(chart, Affine2D.Identity)
page.DrawPicture(chart, Affine2D.Scaling(2.).Then(Affine2D.Translation(100., 0.)), RectD(0., 0., 50., 100.))
let ink = page.Build().InkBounds // x 4, y 16.5, width 196, height 165.5
```

## Write it as SVG

Save the page from the last example. The title and description are for people who cannot see the picture.

```csharp
var options = new SvgOptions
{
    Title = "Three bars",
    Description = "The second bar is the tallest. The first two are shown again at twice the size.",
};
using var file = File.Create("bars.svg");
SvgWriter.Write(page.Build(), file, options);
```

```fsharp
let options =
    SvgOptions(
        Title = "Three bars",
        Description = "The second bar is the tallest. The first two are shown again at twice the size."
    )

let save () =
    use file = System.IO.File.Create "bars.svg"
    SvgWriter.Write(page.Build(), file, options)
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
- **Colors.** `Rgba32` is sRGB, and its alpha does not change the other three numbers. `Colors` has the CSS values, so
  `Colors.Green` is dark.
- **Pens.** The defaults are those of SVG: pointed corners up to a limit of 4, ends that stop at the last point, and
  solid lines. A transform that enlarges a picture widens its strokes too.
- **Pictures.** A picture never changes once it is built, and the builder copies the arrays that it is given. Later
  marks cover earlier ones. Marks that plainly paint nothing are left out, such as a fill whose points are all in
  line.
- **Rectangles that touch.** Fill them in one `FillRectangles` call. Filled one at a time, a viewer can show a faint
  line between them.
- **Nested pictures.** A clip is in the coordinates of the picture that it cuts. With no clip, everything shows, even
  beyond the page of the nested picture. `DrawPicture` rejects a transform that has no inverse.
- **Ink bounds.** `Picture.InkBounds` holds everything painted, but it can be larger. A pen with pointed corners counts
  as reaching its miter limit, which is four times half its width unless you change it. Set `Join` to `LineJoin.Round`
  for closer bounds.
- **SVG.** One unit is one CSS pixel, or 1/96 of an inch. Every point that shows is within 0.002 units of its exact
  place. The culture does not change the file, and the stream stays open. A viewer cuts off whatever lies outside the
  page, unless it shows the file in a box of another shape.
- **Limits of SVG viewers.** Record a picture in the units of the page where you can. Some viewers lose or misplace
  marks when a nested picture is drawn at less than 1/4000 of its size or at more than 500 times its size, when marks
  are more than 100,000 units from the page, or when pictures are nested more than 250 deep.
- **SVG on a web page.** Give each file its own `img` element. Every file uses names such as `clip1`. If you paste two
  into one page, the second can pick up a shape or a clip from the first. Describe the picture in the `alt` attribute,
  because an `img` element hides the title and description in the file.

See the [drawing design](../../../docs/drawing.md) for the proposed API and its scope.

Drawing references no other Axiotypic library. A later `Axiotypic.Drawing.Text` library will record text from
[Typography](../../../typography/src/Axiotypic.Typography/README.md) in a picture.
