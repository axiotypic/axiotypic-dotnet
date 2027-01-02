# Axiotypic.Drawing

This library records 2D pictures and writes SVG using only .NET. It handles paths, fills, strokes, transforms and
clips. It does not read fonts, lay out text or export PNG. To draw text, add
[Axiotypic.Drawing.Text](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing.Text/README.md)
and load only trusted fonts.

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
var place = Affine2D.CreateRotationDegrees(90).Then(Affine2D.CreateTranslation(50, 20));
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
let place = Affine2D.CreateRotationDegrees(90.).Then(Affine2D.CreateTranslation(50., 20.))
let start = place.Transform path.Points[0] // the rightmost point, (10, 0), lands at (50, 30)
```

### Turn or scale about a center

Without a center, a turn or a scale keeps the origin in place. Give a center to keep another point in place,
apart from rounding.

```csharp
var center = new PointD(50, 20);
var turn = Affine2D.CreateRotationDegrees(90, center);
var twice = Affine2D.CreateScale(2, center);
var mirror = Affine2D.CreateScale(-1, 1, center); // swaps left and right

var below = turn.TransformPoint(new(60, 20));     // (50, 30)
var farther = twice.TransformPoint(new(60, 20));  // (70, 20)
var opposite = mirror.TransformPoint(new(60, 20)); // (40, 20)
```

```fsharp
let center = PointD(50., 20.)
let turn = Affine2D.CreateRotationDegrees(90., center)
let twice = Affine2D.CreateScale(2., center)
let mirror = Affine2D.CreateScale(-1., 1., center) // swaps left and right

let below = turn.TransformPoint(PointD(60., 20.)) // (50, 30)
let farther = twice.TransformPoint(PointD(60., 20.)) // (70, 20)
let opposite = mirror.TransformPoint(PointD(60., 20.)) // (40, 20)
```

### Transform a point or a vector

A translation moves a point and leaves a vector unchanged. `TransformPoint` and `TransformVector` say which you mean.
`Transform` takes either one.

```csharp
var shift = Affine2D.CreateTranslation(10, 10);
var moved = shift.TransformPoint(new(1, 2));  // (11, 12)
var same = shift.TransformVector(new(1, 2));  // (1, 2)
var step = moved.Subtract(start: new(1, 2));  // (10, 10)
```

```fsharp
let shift = Affine2D.CreateTranslation(10., 10.)
let moved = shift.TransformPoint(PointD(1., 2.)) // (11, 12)
let same = shift.TransformVector(VectorD(1., 2.)) // (1, 2)
let step = moved.Subtract(start = PointD(1., 2.)) // (10, 10)
```

In C#, the compiler cannot tell whether a bare `new(1, 2)` is a point or a vector in a call to `Transform` or
`PointD.Subtract`, even if you declare the type of the result. It reports CS0121. Write the type, as in
`new PointD(1, 2)`, or name the argument:

| Method | For a point | For a vector |
| --- | --- | --- |
| `Affine2D.Transform` | `point: new(1, 2)` | `vector: new(1, 2)` |
| `PointD.Subtract` | `start: new(1, 2)` | `displacement: new(1, 2)` |

The second argument of `Affine2D.CreateScale` can be a factor or a center, so name a center that leaves out its type:
`CreateScale(2, center: new(1, 2))`.

### Update calls from version 0.27.0

Up to version 0.27.0, the methods that create a transform had other names. Update all Axiotypic packages to the same
version, even if your code never calls these methods. Some of the other packages call the old names in version 0.27.0, so
they fail with a newer version of this one. Then rename each call in C# and F#, and rebuild your code. The arguments and
results are the same.

| Up to 0.27.0 | Now |
| --- | --- |
| `Affine2D.Translation(x, y)` | `Affine2D.CreateTranslation(x, y)` |
| `Affine2D.Scaling(factor)` | `Affine2D.CreateScale(factor)` |
| `Affine2D.Scaling(x, y)` | `Affine2D.CreateScale(x, y)` |
| `Affine2D.RotationDegrees(degrees)` | `Affine2D.CreateRotationDegrees(degrees)` |

The new names also have overloads that take a center. In a few places, the compiler then needs a name or a type too:

```csharp
// Up to 0.27.0: Affine2D.Scaling(2, default)
var flat = Affine2D.CreateScale(2, y: default);

// Up to 0.27.0: var rotate = Affine2D.RotationDegrees;
Func<double, Affine2D> rotate = Affine2D.CreateRotationDegrees;
```

```fsharp
// Up to 0.27.0: let scale x y = Affine2D.Scaling(x, y)
let scale x (y: float) = Affine2D.CreateScale(x, y)
```

## Arrange rectangles

Keep each label that fits on the page and does not cover an earlier one. Then find the area in use and a place for a note
in the middle of the panel.

```csharp
var page = new RectD(new PointD(0, 0), new SizeD(200, 100));
var panel = new RectD(20, 10, 120, 60);
RectD[] labels = [new(25, 15, 40, 12), new(60, 20, 40, 12), new(130, 15, 40, 12)];

var shown = new List<RectD>();
foreach (var label in labels)
{
    if (page.Contains(label) && !shown.Exists(label.IntersectsWith))
        shown.Add(label); // the first and the third
}

var used = shown.Aggregate(panel, RectD.Union); // x 20, y 10, width 150, height 60
var cut = RectD.Intersect(labels[2], panel); // the part inside the panel: x 130, y 15, width 10, height 12
var note = new RectD(panel.Center - new VectorD(20, 10), new SizeD(40, 20)); // x 60, y 30
```

```fsharp
let page = RectD(PointD(0., 0.), SizeD(200., 100.))
let panel = RectD(20., 10., 120., 60.)
let labels = [ RectD(25., 15., 40., 12.); RectD(60., 20., 40., 12.); RectD(130., 15., 40., 12.) ]

let place (shown: RectD list) (label: RectD) =
    if page.Contains label && not (List.exists label.IntersectsWith shown) then
        label :: shown // the first and the third
    else
        shown

let shown = labels |> List.fold place [] |> List.rev
let used = shown |> List.fold (fun area label -> RectD.Union(area, label)) panel // x 20, y 10, width 150, height 60
let cut = RectD.Intersect(labels[2], panel) |> Option.ofNullable // the part inside the panel
let note = RectD(panel.Center - VectorD(20., 10.), SizeD(40., 20.)) // x 60, y 30
```

- **Points on an edge.** `Contains` counts the left and top edges as inside, but not the right and bottom. If the right
  edge of one cell in a grid is exactly the left edge of the next, a point on that line is in one cell only.
- **Cells that do not quite meet.** Rounding can make those two edges differ. If cells start at multiples of 0.1 and are
  0.1 wide, the one at `12 * 0.1` ends just after `13 * 0.1`, so it overlaps the next. The one at `5 * 0.1` ends just
  before `6 * 0.1`, which leaves a gap. To put each point in one cell, take the last cell that starts at or before it.
- **Rectangles inside others.** `Contains` also takes a rectangle, whose edges can touch those around it. A rectangle
  contains itself.
- **Touching is not overlapping.** `IntersectsWith` needs some shared area. If there is none, `Intersect` has no value,
  which is `null` in C#. It never returns a rectangle without an area.
- **No width or no height.** Such a rectangle contains no point and overlaps nothing, even inside another. `Union` still
  reaches out to it, and `default(RectD)` is a point at the origin.
- **Rounding.** Comparisons use the four edges exactly. If a pair of edges comes from one input, the result keeps that
  width or height. If both inputs have the same edges but different lengths, `Union` takes the larger length and
  `Intersect` the smaller. A new length can round up by one step of a double. For a rectangle that starts far from zero
  and ends near it, that can move the right or bottom edge by a whole unit or more. The result of `Intersect(a, b)` can
  then reach past `a` and overlap a rectangle that `a` only touches.

## Choose a color

Use a name from `Colors` or three numbers for an opaque color. To share a color with CSS, Matplotlib or R, use
hexadecimal text.

```csharp
var blue = Rgba32.FromRgb(70, 130, 180);
var purple = Rgba32.ParseHex("#8B5CF6");
var faded = Rgba32.ParseHex("#8B5CF680"); // alpha 128
if (Rgba32.TryParseHex("#8b5cf6", out var color))
    Console.WriteLine(color.ToHexString()); // #8B5CF6
```

```fsharp
let blue = Rgba32.FromRgb(70uy, 130uy, 180uy)
let purple = Rgba32.ParseHex "#8B5CF6"
let faded = Rgba32.ParseHex "#8B5CF680" // alpha 128

match Rgba32.TryParseHex "#8b5cf6" with
| true, color -> printfn "%s" (color.ToHexString()) // #8B5CF6
| false, _ -> ()
```

- **Forms.** Write `#RRGGBB` for an opaque color or `#RRGGBBAA` with the alpha last, in upper or lower case. The text
  needs the `#`. Short forms such as `#F80`, color names and spaces around the text are not accepted.
- **Invalid text.** `ParseHex` throws `FormatException`, or `ArgumentNullException` for a null string. `TryParseHex`
  returns `false` and gives `Colors.Transparent`. Both take a string or a span of characters.
- **Output.** `ToHexString` uses upper case. It leaves out the alpha of an opaque color and writes any other alpha, so
  reading the text back gives the same four numbers.
- **Alpha first.** Some .NET libraries, such as WPF, write `#AARRGGBB`. Move the alpha to the end before you parse such
  text, because both orders have eight digits.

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
page.DrawPicture(chart, Affine2D.CreateScale(2).Then(Affine2D.CreateTranslation(100, 0)), new RectD(0, 0, 50, 100));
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
page.DrawPicture(chart, Affine2D.CreateScale(2.).Then(Affine2D.CreateTranslation(100., 0.)), RectD(0., 0., 50., 100.))
let ink = page.Build().InkBounds // x 4, y 16.5, width 196, height 165.5
```

### Outline and fill simple shapes

Rectangles, ellipses and circles need no path of their own. Give the geometry first and the pen or color last.

```csharp
var shapes = new PictureBuilder(new SizeD(120, 50));
shapes.DrawRectangle(new RectD(5, 5, 30, 40), new Pen(Colors.Black, 1) { Dashes = [4, 2] });
shapes.FillEllipse(new RectD(45, 10, 30, 30), Colors.SteelBlue);
shapes.DrawEllipse(new RectD(45, 10, 30, 30), new Pen(Colors.Black, 1));
shapes.FillCircle(new PointD(100, 25), 15, Colors.Silver);
shapes.DrawCircle(new PointD(100, 25), 15, new Pen(Colors.Black, 1));

// A square with a round hole.
var plate = new PathBuilder(FillRule.EvenOdd);
plate.AddRectangle(new RectD(0, 0, 20, 20));
plate.AddCircle(new PointD(10, 10), 5);
```

```fsharp
open System.Collections.Immutable

let shapes = PictureBuilder(SizeD(120., 50.))
shapes.DrawRectangle(RectD(5., 5., 30., 40.), Pen(Colors.Black, 1., Dashes = ImmutableArray.Create(4., 2.)))
shapes.FillEllipse(RectD(45., 10., 30., 30.), Colors.SteelBlue)
shapes.DrawEllipse(RectD(45., 10., 30., 30.), Pen(Colors.Black, 1.))
shapes.FillCircle(PointD(100., 25.), 15., Colors.Silver)
shapes.DrawCircle(PointD(100., 25.), 15., Pen(Colors.Black, 1.))

// A square with a round hole.
let plate = PathBuilder FillRule.EvenOdd
plate.AddRectangle(RectD(0., 0., 20., 20.))
plate.AddCircle(PointD(10., 10.), 5.)
```

- **Start and direction.** A rectangle starts at its top left, and an ellipse or circle at its right. Dashes start there
  too. All run clockwise on the page, as in SVG. Under the nonzero rule, nested shapes add to each other. Under the
  even-odd rule, the inner one is a hole.
- **Shapes with no area.** They fill nothing. An outline with no width or no height shows as a line. One with neither
  shows only as the cap of the pen, so the default pen leaves it out.

## Write it as SVG

Save the page with the three bars. The title and description are for people who cannot see the picture.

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

## Draw it another way

To draw a picture on a screen or in another format, derive from `PictureSink` and pass it to `Replay`. The marks arrive
in paint order. This one finds the text of a picture and counts its shapes, including those of the letters.

```csharp
var reader = new Reader();
page.Build().Replay(reader);
var shapes = reader.Shapes; // 10, because the bars are one shape and the chart is placed twice

internal sealed class Reader : PictureSink
{
    public int Shapes { get; private set; }

    public List<string> Texts { get; } = [];

    public override void FillPath(Path2D path, Rgba32 color) => Shapes++;

    public override void DrawPath(Path2D path, Pen pen) => Shapes++;

    public override void DrawSymbols(Path2D symbol, ReadOnlySpan<PointD> positions, Rgba32? fill, Pen? outline) =>
        Shapes += positions.Length;

    // Return false to skip the marks of this picture.
    public override bool BeginPicture(Picture picture, Affine2D transform, RectD? clip) => true;

    public override void EndPicture()
    {
    }

    public override bool BeginText(string text, Picture outlines, PointD baseline)
    {
        Texts.Add(text);
        return base.BeginText(text, outlines, baseline);
    }
}
```

```fsharp
type Reader() =
    inherit PictureSink()
    member val Shapes = 0 with get, set
    member val Texts = ResizeArray<string>()
    override this.FillPath(_, _) = this.Shapes <- this.Shapes + 1
    override this.DrawPath(_, _) = this.Shapes <- this.Shapes + 1
    override this.DrawSymbols(_, positions, _, _) = this.Shapes <- this.Shapes + positions.Length
    // Return false to skip the marks of this picture.
    override _.BeginPicture(_, _, _) = true
    override _.EndPicture() = ()

    override this.BeginText(text, outlines, baseline) =
        this.Texts.Add text
        base.BeginText(text, outlines, baseline)

let reader = Reader()
page.Build().Replay reader
let shapes = reader.Shapes // 10, because the bars are one shape and the chart is placed twice
```

A renderer applies the transform and clip of each open picture. This reader counts recorded shapes, including any
hidden by a clip. If a callback throws, replay stops immediately and the sink can be left with open pictures or parts.

Give the builder one item number per position with `DrawNumberedSymbols`, per contour with `FillNumberedPath`, or per
clipped picture with `DrawNumberedPicture`. A sink receives these numbers in `DrawNumberedSymbols`, `FillNumberedPath`
and `BeginNumberedPicture`, respectively. The builder copies the numbers. They stay out of SVG and PNG files.

```csharp
PointD[] visits = [new(10, 20), new(30, 40)];
int[] rows = [4, 7];
builder.DrawNumberedSymbols(disc.Build(), visits, rows, Colors.White);
```

```fsharp
let visits = [| PointD(10., 20.); PointD(30., 40.) |]
let rows = [| 4; 7 |]
builder.DrawNumberedSymbols(disc.Build(), visits, rows, Colors.White)
```

## Reuse a pen

Copy a pen to change one option and keep the rest, including the miter limit.

```csharp
var dashed = new Pen(Colors.Black, 2) { Dashes = [4, 2], MiterLimit = 10 };
var shifted = new Pen(dashed) { DashPhase = 1 };
var solid = new Pen(dashed) { Dashes = [] };
```

```fsharp
open System.Collections.Immutable

let dashed = Pen(Colors.Black, 2., Dashes = ImmutableArray.Create(4., 2.), MiterLimit = 10.)
let shifted = Pen(dashed, DashPhase = 1.)
let solid = Pen(dashed, Dashes = ImmutableArray.Empty)
```

`Dashes` and `DashPhase` are in logical units along the path. They do not depend on the width of the pen. The first pen
draws 4 units and skips 2. The second starts 1 unit into the pattern, so it draws 3, skips 2 and then draws 4. Matplotlib
and R usually multiply dash lengths by the line width. To match them, multiply the lengths yourself. Round and square caps
make each dash longer by the width of the pen in total, and each gap shorter by the same amount.

## Read a path

Go through a path one segment at a time. Each has a command and the points that the command uses. This adds up the
straight lines of a path, including the one that closes a contour, and leaves out the curves.

```csharp
static double StraightLength(Path2D path)
{
    PointD start = default, last = default;
    var length = 0.0;
    foreach (var segment in path.EnumerateSegments())
    {
        var end = segment.Command == PathCommand.Close ? start : segment.Points[^1];
        if (segment.Command == PathCommand.Move)
            start = end;
        else if (segment.Command is PathCommand.Line or PathCommand.Close)
            length += (end - last).Length;
        last = end;
    }

    return length;
}
```

```fsharp
let straightLength (path: Path2D) =
    let mutable start = PointD(0., 0.)
    let mutable last = start
    let mutable length = 0.

    for segment in path.EnumerateSegments() do
        match segment.Command with
        | PathCommand.Move ->
            start <- segment.Points[0]
            last <- start
        | PathCommand.Line ->
            length <- length + (segment.Points[0] - last).Length
            last <- segment.Points[0]
        | PathCommand.Close ->
            length <- length + (start - last).Length
            last <- start
        | _ -> last <- segment.Points[segment.Points.Length - 1]

    length
```

| Command | Points, in order |
| --- | --- |
| `Move` | The start of the contour |
| `Line` | The end |
| `Quadratic` | The control point, then the end |
| `Cubic` | The first control point, the second, then the end |
| `Close` | None |

- **The point before.** A segment leaves out the point where its line or curve starts. Keep the last point of the
  segment before, as `last` does here. `Close` returns to the point of the latest `Move`.
- **Separate spans.** `Path2D.Commands` and `Path2D.Points` hold the same data without the pairing. Each command
  uses zero to three points. Even when the spans have the same length, `Points[i]` may belong to a different command than
  `Commands[i]`.
- **How long the data lasts.** Segments and spans are views of the path and copy no points. They never change. You can
  store a segment in a list, and it keeps the points in memory. C# and F# do not let you store a span there, so call
  `ToArray` on it.
- **Memory.** A loop allocates nothing. LINQ and the F# `Seq` functions also work, and allocate a few objects.

## What to know

- **Coordinates.** X grows to the right and Y grows downward. Inputs must be finite. Arithmetic on points, vectors
  and transforms throws `OverflowException` if a calculation overflows, even in an intermediate step.
  `VectorD.Length` can return infinity.
- **Points and vectors.** A `PointD` is a position and a `VectorD` is a distance to move. Subtracting two points gives a
  vector. A translation moves a point and leaves a vector unchanged.
- **Rectangles.** `RectD` takes x, y, width and height, or a location and a size, and rejects negative lengths.
  `RectD.FromCorners` takes two opposite corners in any order. `Left` and `Top` are the same as `X` and `Y`.
- **Transforms.** `first.Then(second)` applies `first`, then `second`. In C#, start from `Affine2D.Identity`, because
  `default(Affine2D)` moves every point to the origin. `TryInvert` returns `false` for that one.
- **Paths.** Start each contour with `MoveTo`, even after `Close`. A path never changes once it is built.
  `EnumerateSegments` [reads it back](#read-a-path).
- **Bounds.** `Path2D.Bounds` measures the curves themselves and excludes the stroke. It has no value for an empty path.
- **Colors.** `Rgba32` is sRGB, and its alpha does not change the other three numbers. `Colors` has the CSS values, so
  `Colors.Green` is dark. `new Rgba32 { R = 255 }` leaves the alpha at zero, so nothing shows. Use `Rgba32.FromRgb` for
  an opaque color.
- **Pens.** The defaults are those of SVG: pointed corners up to a limit of 4, ends that stop at the last point, and
  solid lines. A transform that enlarges a picture widens its strokes too. A pen never changes, but `new Pen(pen)` copies
  one so that you can [change some options](#reuse-a-pen).
- **Pictures.** A picture never changes once it is built, and the builder copies the arrays that it is given. Later
  marks cover earlier ones. Marks that plainly paint nothing are left out, such as a fill whose points are all in line.
- **Rectangles that touch.** Fill them in one `FillRectangles` call to avoid faint seams. Overlaps receive the color
  once. A rectangle contributes nothing if its opposite edges round to the same coordinate.
- **Nested pictures.** A clip uses the coordinates of the picture it cuts. Without a clip, even marks beyond the nested
  page can show. `DrawPicture` rejects a transform if `TryInvert` returns `false`.
- **Named parts.** `DrawPart(picture, name)` draws the marks of another picture in place and remembers their name. It
  leaves the SVG file unchanged. `MixedSvgWriter` in the
  [Raster package](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing.Raster/README.md)
  uses the name to turn a dense part into a bitmap.
- **Ink bounds.** `Picture.InkBounds` allows room for the longest corner a pen can draw. With the default miter limit
  of 4, this is twice the pen width from the corner. The bounds can include blank areas, even a whole path whose
  contours cancel each other out.

## Use the SVG file

- **Units.** One unit is one CSS pixel, or 1/96 of a CSS inch. The writer aims to keep coordinate rounding within
  0.002 units on the page. It uses the same number format in every culture and leaves the stream open.
- **Hidden content.** A clip can hide a mark while leaving its geometry and original text in the file. Remove sensitive
  data before drawing.
- **Repeated marks.** A small file can take a long time to display. If others supply the data, limit the total number
  of copies a viewer must draw, including nested copies, and the number of dashes along each path.
- **Limits of SVG viewers.** Record a picture in the units of the page where you can. Some viewers lose or misplace
  marks when a nested picture is drawn at less than 1/4000 of its size or at more than 500 times its size, when marks
  are more than 100,000 units from the page, or when pictures are nested more than 250 deep.
- **SVG on a web page.** Give each file its own `img` element. Describe the picture in the `alt` attribute, because an
  `img` element hides the title and description in the file.

### Put several files inline in one page

By default, the writer names shapes and clips `symbol1`, `clip1` and so on. A browser looks up each name in the whole
HTML page. If two inline files use the same name, the second can show shapes from the first, even the wrong letters
in a label. Use separate `img` elements or give each inline file its own `IdPrefix`.

```csharp
using var html = File.Create("report.html");
html.Write("<!DOCTYPE html><meta charset=utf-8><title>Report</title>"u8);
SvgWriter.Write(chart, html, new SvgOptions { Title = "Three bars", IdPrefix = "chart-" });
SvgWriter.Write(page.Build(), html, new SvgOptions { Title = "Three bars, twice", IdPrefix = "page-" });
```

```fsharp
let saveReport () =
    use html = System.IO.File.Create "report.html"
    html.Write("<!DOCTYPE html><meta charset=utf-8><title>Report</title>"B)
    SvgWriter.Write(chart, html, SvgOptions(Title = "Three bars", IdPrefix = "chart-"))
    SvgWriter.Write(page.Build(), html, SvgOptions(Title = "Three bars, twice", IdPrefix = "page-"))
```

The names become `chart-symbol1`, `page-symbol1` and so on. Start a prefix with an ASCII letter, and use only ASCII
letters, digits, hyphens and underscores. Each file starts with an XML declaration, which a browser ignores inside an
HTML page.

See the [drawing design](https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/drawing.md) for the SVG
precision rules. To write pixels or PNG, add
[Axiotypic.Drawing.Raster](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing.Raster/README.md).
