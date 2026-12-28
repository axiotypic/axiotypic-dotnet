# Drawing in managed .NET

`Axiotypic.Drawing` records pictures for reuse at different sizes and writes them as SVG. A picture can be a small
symbol, an illustration or a complete page. It holds no application callbacks or platform handles. See the
[family plan](drawing-typography-plan.md) for the package boundaries and the [bitmap renderer](#bitmaps) for PNG export.

## A standalone drawing

Draw a report label with a [Typography](typography.md) `TextStyle` that specifies the font. The name starts on the left.
The final pen position for the value is x = 288. Both texts sit on the same baseline.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;

static Picture Label(TextStyle style, string name, string value)
{
    var left = TextLayout.SingleLine(name, style);
    var right = TextLayout.SingleLine(value, style);
    double valueX = 288 - right.Advance;
    if (12 + left.Advance + 8 > valueX)
        throw new ArgumentException("Label needs more space.", nameof(name));

    var page = new PictureBuilder(new SizeD(300, 44));
    page.FillRectangle(new RectD(0, 0, 300, 44), Colors.White);
    page.DrawText(left, new PointD(12, 26), Colors.Black);
    page.DrawText(right, new PointD(valueX, 26), Colors.Black);
    page.DrawLine(new PointD(12, 36), new PointD(288, 36), new Pen(Colors.Gray, 1));
    return page.Build();
}
```

```fsharp
open Axiotypic.Drawing
open Axiotypic.Drawing.Text
open Axiotypic.Typography

let label (style: TextStyle) (name: string) (value: string) =
    let left = TextLayout.SingleLine(name, style)
    let right = TextLayout.SingleLine(value, style)
    let valueX = 288. - right.Advance
    if 12. + left.Advance + 8. > valueX then
        invalidArg "name" "Label needs more space."

    let page = PictureBuilder(SizeD(300., 44.))
    page.FillRectangle(RectD(0., 0., 300., 44.), Colors.White)
    page.DrawText(left, PointD(12., 26.), Colors.Black)
    page.DrawText(right, PointD(valueX, 26.), Colors.Black)
    page.DrawLine(PointD(12., 36.), PointD(288., 36.), Pen(Colors.Gray, 1.))
    page.Build()
```

The example checks the gap between pen positions. Italics and accents can extend beyond them. To check for collisions,
use `ToRectD` to move each line's ink bounds to its baseline, then compare the rectangles with each other and the clip.

## A small recording API

| Type or operation | Contract to test |
| --- | --- |
| `PointD`, `VectorD`, `SizeD`, `RectD` | Immutable double-precision values in logical coordinates. Subtracting one point from another gives a `VectorD`. `RectD` takes x, y, width and height. `RectD.FromCorners` takes two opposite corners in any order, which suits a bar below zero or on a reversed axis. Reject non-finite inputs and negative sizes. |
| `Affine2D` | A translation moves a point and leaves a vector unchanged. `first.Then(second)` applies `first`, then `second`. `RotationDegrees` takes degrees, so quarter turns are exact. Start from `Affine2D.Identity`. In C#, `default(Affine2D)` holds only zeros and has no inverse. |
| `Rgba32`, `Colors`, `Pen` | `Rgba32` holds three sRGB bytes and a separate alpha byte. `Colors` gives named CSS colors. A pen holds color, width, join, cap, miter limit, an immutable array of dash lengths and a phase. An empty array gives a solid stroke. |
| `PathBuilder` → `Path2D` | Start each contour with a move, then add lines, quadratic or cubic curves and an optional close. The builder's fill rule applies to all contours. `AddEllipse` uses eight cubic curves. For a circle of radius 300, the largest error is about 0.0013 units. |
| `PictureBuilder` → `Picture` | Ordered fills, strokes, polylines, symbol batches, clipped subpictures and text via an extension. `Build` snapshots the current state. Further edits cannot alter earlier pictures. |
| `FillRectangles(rectangles, color)` | Fill many rectangles as one path. A browser smooths the edges of each shape separately, so a faint line can show between two shapes that meet partway across a pixel. |
| `DrawPicture(picture, transform, clip)` | Place a picture inside another. The transform must pass `TryInvert`. The clip uses the child's coordinates and moves with the child. Without a clip, the child can show beyond its own page. |
| `DrawSymbols(symbol, positions, fill, outline)` | Share one immutable `Path2D` across a batch. The builder copies the positions. Each copy gets its fill and optional outline before the next copy starts. A transparent fill leaves only the outline. |
| `SvgWriter.Write(picture, stream)` | Standalone SVG with stable ordering and IDs, glyph outlines and optional title and description. The stream stays open. |
| `Rasterizer.Render`, `RenderInto` and `PngWriter.Write` | Second increment. Separate the owned bitmap, caller-supplied destination and encoded stream use cases. All consume the same `Picture`. |

The origin is at the top left. The x axis points right and the y axis points down. A positive quarter turn sends a
rightward vector down. Apply the child transform first, then its parent's. Use `TryInvert` to map a point back to
child coordinates. A logical inch is 96 units, so a six-inch picture spans 576 units. Printing it at 300 pixels per
inch takes 1800 pixels across.

Use each builder from one thread at a time. Threads can share the paths and pictures it builds. Batch methods take
arrays or spans and copy the data they need. F# can pass an array directly and call one builder method per line.

### Shapes that touch or repeat

Draw three bars, one of them below zero, and put a disc at the end of each. Then place the
picture twice, once upright and once after a quarter turn.

```csharp
double[] heights = [3, -1, 2];
var bars = new RectD[heights.Length];
var ends = new PointD[heights.Length];
for (int i = 0; i < heights.Length; i++)
{
    double top = 60 - 15 * heights[i];
    bars[i] = RectD.FromCorners(new PointD(30 * i, 60), new PointD(30 * (i + 1), top));
    ends[i] = new PointD(30 * i + 15, top);
}

var disc = new PathBuilder();
disc.AddEllipse(new PointD(0, 0), 4, 4);

var builder = new PictureBuilder(new SizeD(90, 90));
builder.FillRectangles(bars, Colors.SteelBlue);
builder.DrawSymbols(disc.Build(), ends, Colors.White, new Pen(Colors.Black, 1));
var chart = builder.Build();

var page = new PictureBuilder(new SizeD(200, 100));
page.DrawPicture(chart, Affine2D.Translation(5, 5));
page.DrawPicture(chart, Affine2D.RotationDegrees(90).Then(Affine2D.Translation(195, 5)));
var twice = page.Build();
```

```fsharp
let tops = [| 3.; -1.; 2. |] |> Array.map (fun height -> 60. - 15. * height)
let bars =
    tops
    |> Array.mapi (fun i top ->
        RectD.FromCorners(PointD(30. * float i, 60.), PointD(30. * float (i + 1), top)))
let ends = tops |> Array.mapi (fun i top -> PointD(30. * float i + 15., top))

let disc = PathBuilder()
disc.AddEllipse(PointD(0., 0.), 4., 4.)

let builder = PictureBuilder(SizeD(90., 90.))
builder.FillRectangles(bars, Colors.SteelBlue)
builder.DrawSymbols(disc.Build(), ends, Colors.White, Pen(Colors.Black, 1.))
let chart = builder.Build()

let page = PictureBuilder(SizeD(200., 100.))
page.DrawPicture(chart, Affine2D.Translation(5., 5.))
page.DrawPicture(chart, Affine2D.RotationDegrees(90.).Then(Affine2D.Translation(195., 5.)))
let twice = page.Build()
```

The rotation sends (x, y) to (−y, x). After translation, the rotated page spans x = 105 to 195. The chart's ink bounds
span y = 9 to 81 before rotation, so the rotated ink bounds span x = 114 to 186.

### Bounds, clips and strokes

`Picture.Size` sets the page size. `Path2D.Bounds` measures a path, including turns between the ends of a curve.
`Picture.InkBounds` includes strokes and transforms. An empty picture has no bounds. A nonempty one can have bounds
even when no ink shows, for example when two contours cancel. A path with no area can still have a visible stroke.

Allow for the longest corner the pen permits. Rounding two nearby points can change an angle and lengthen a corner.
Round bounds outward when scaling or moving a picture, so a narrow mark far from the origin keeps its width.
Skip a nested picture only if its bounds miss the clip. Clip large off-screen segments before indexing pixels.

Use [SVG painting rules](https://www.w3.org/TR/SVG2/painting.html) as the reference for fill rules, joins and dashes.
Close open subpaths for filling while preserving open stroke ends. Restart dash phase at a new subpath and preserve it
through clipping. Test a self-intersection and nested contours under even-odd and nonzero fill. Start with rectangular
clips. Arbitrary polygon intersection can wait for a concrete use such as cutting a diagram shape into regions.

### Text bridge

[`Axiotypic.Drawing.Text`](../drawing/src/Axiotypic.Drawing.Text/README.md) supplies `DrawText` for a positioned line.
Use the start of its baseline as the anchor. `ToRectD` translates the line's [`TextBounds`](typography.md#public-values)
to that anchor. A space advances the pen without painting. The [glyph placement contract](typography.md#coordinates-and-metrics)
describes the change in direction of the y axis.

The bridge caches a path per font face and glyph ID. The picture holds the paths, positions, color and original
text. Once recorded, it needs no font stream or parser. The SVG writer emits outlines. Respect the face's allowed uses.

## Output choices

### SVG

Use `XmlWriter` with escaped content, stable identifiers, a view box, clips, title and description.
Reuse symbol definitions and keep output free of scripts and external resources.

Define each symbol shape, clip and repeated picture once. Two shapes or pictures share a definition if they are the
same object. Clips share a definition if their path data match. A picture doubled sixty times makes a small file,
but a viewer could have to draw 2⁶⁰ copies. When others supply the data, limit the total copies and dash repeats.

Clipping only changes what shows. Hidden paths and label text can still appear in the SVG. Remove sensitive data
before recording the picture.

Name the definitions `symbol1`, `clip1` and `picture1`, and count up. Each picture comes before the pictures inside it,
and the symbols and clips follow the order of the pictures that use them. Two files can use the same names, so a web
page that holds both should give each its own `img` element. That element hides the title and description in the file,
so the page needs its own `alt` text. To put several files straight into one page, give each a different
`SvgOptions.IdPrefix`. The writer puts it in front of every name and changes nothing else. It accepts only ASCII letters,
digits, hyphens and underscores, with a letter first, so that no reference needs an escape.

Write numbers in the invariant culture with `TryFormat`, by these rules.

* Use three decimals for a position or a length, and nine for each number of a transform. With three decimals for
  the factors, the far corner of a rotated 1200 × 800 group would move by up to 1 unit.
* Give a shape that is drawn enlarged more decimals, so that enlarging it does not enlarge the
  rounding error on the page. A shape that is drawn at several sizes gets enough for the largest.
* Give a transform more decimals when it applies to points more than 10,000 units away, or when more than 20 transforms
  apply to one point.
* Give a stroke more decimals when neighboring points are less than 0.1 units apart. A pen turns with every segment,
  however short, and rounding would turn a short one. Join points that are within 0.0001 units of each other.
* Keep extra digits when rounding a transform could collapse a picture to a line or reverse its orientation.
* Use nine decimals for dash lengths and phase. For page dimensions, stroke widths, dash lengths and phases below
  0.001 in magnitude, keep at least three significant digits so a nonzero value stays nonzero.
* Round a miter limit up, so that a corner that just meets it keeps its point. Write no limit above 10,000, because
  some viewers then leave out the whole line.
* Never put a minus sign on zero. .NET writes a tiny negative number as `-0.000`.
* Use exact values for quarter turns in place of sine and cosine.

The target for coordinate rounding is 0.002 units on the page. With three decimals, each axis can move by 0.0005,
so the combined distance is at most 0.00071. A symbol and its position use up to 0.00142 together. Joining points
allows another 0.0001, which leaves 0.00048 for transforms. This budget covers decimal formatting. Calculations on
large coordinates can lose precision before formatting, and values on a rounding boundary can differ across platforms.

Correct numbers are not enough, because viewers have limits.

* **Distant pictures.** Browsers hold numbers in single precision. A mark recorded at 1,790,000,000 units, which is a
  date in seconds, would move by up to 64 units. When the part of a nested picture that shows is more than 10,000 units
  from its own origin, measure the picture from a point near that part and correct its transform. Copies of one picture
  share that point. A browser can therefore still misplace one of two copies that show distant parts of the same
  picture.
* **Open clips.** A huge number is the way to leave one side of a clip open, but viewers lose a clip with such an edge.
  Move an edge closer when it is more than 10,000 units from the ink and also more than 10 times the size of the ink.
* **Deep nesting.** Some viewers reject files with more than 256 nested elements. Omit groups without a transform,
  clip or title. Above 64 levels of nested pictures, turn off indentation so file size grows linearly with depth.
* **Extreme scales.** Leave these to the caller. Chromium, resvg and CairoSVG drew every mark that was tried when each
  nested picture was drawn at between 1/4000 and 500 times its size, and lay within 100,000 units of the page. Beyond
  that, at least one of them lost or misplaced marks.

The writer carries labels as outlines. Two other ways can come later.

* **Outlines** are the default. They use the recorded paths and placements, with one definition for each distinct glyph.
  A glyph stays in font units, and its group is scaled, so one definition serves every size. Put the original string
  in a title on each label's group, and in the description of the document. The description lists each different string
  once, in paint order, after the caller's own. Write U+FFFD for a character that XML does not allow. The viewer
  needs no font and cannot select the outlines as text. Different viewers can still draw the edges differently.
* **Text elements**, later, can be an option. They use [SVG text](https://www.w3.org/TR/SVG2/text.html)
  with the original string and direction. The label stays selectable, but the viewer picks the
  font and shapes it again, so widths and line ends can differ from the layout. Name a font family
  the caller supplies. Reject the option when the picture needs exact appearance.
* **Mixed output**, later, accepts already rendered image data for selected groups. Let the caller
  or Raster package coordinate the two writers. SVG must remain usable without a rasterizer.

### Bitmaps

Add [Axiotypic.Drawing.Raster](../drawing/src/Axiotypic.Drawing.Raster/README.md) to render the same picture as
pixels or PNG. SVG alone needs only Drawing.

```csharp
using Axiotypic.Drawing.Raster;

SvgWriter.Write(picture, svg);
PngWriter.Write(picture, png, scale: 2);
using var bitmap = Rasterizer.Render(picture, scale: 1);
bitmap.CopyPixelsTo(destination, stride);
```

```fsharp
open Axiotypic.Drawing.Raster

let export (picture: Picture) (svg: System.IO.Stream) (png: System.IO.Stream) =
    SvgWriter.Write(picture, svg)
    PngWriter.Write(picture, png, scale = 2)
```

Round each positive scaled dimension up once. Reject zero area for a bitmap, invalid scale, overflow and excess memory
before renting a buffer. Output rows are top to bottom with straight RGBA8 in sRGB. With positive stride in bytes,
require `stride >= 4 * width` and at least `(height - 1) * stride + 4 * width` bytes. Use checked arithmetic. Do not
read or write caller padding. Specify transparent black when alpha is zero. For a solid background, composite before
quantizing. Keep streams open. A partial write on cancellation must be reported.

The owned bitmap provides synchronous read-only row access until disposal. Use `Rasterizer.RenderInto` to draw
into an existing buffer. `PngWriter.Write` processes bands of rows without an entire image buffer. The
[dense plot comparison](plotting-rendering.md#a-file-size-comparison) gives a starting workload.

### Geometry and pixels

1. **Prepare paths.** Use double precision for logical coordinates. Store move, line, quadratic, cubic and close
   commands in contiguous buffers with offsets per path. Use `ReadOnlySpan<T>` during traversal. Compose device
   transforms with `Matrix3x2` and `Vector2` where single precision meets the pixel error budget. Keep a double path for
   large offsets. Clip before converting extreme values to integer pixel indices.
2. **Generate coverage.** Start with spans of opaque rectangles, discs for points and stroked
   polylines. Expand strokes into outlines with explicit caps, joins and a miter limit. Flatten
   curves adaptively in device space with a depth limit. Fill contours by scanline with a consistent
   half-open edge rule and nonzero winding. Include holes in glyphs. Validate antialiasing against
   a slow supersampled reference on small fixtures. Avoid a full supersampled image for large plots.
3. **Composite.** Multiply coverage by opacity and apply source-over on premultiplied components in encoded sRGB.
   SVG viewers blend this way by default, so a half-covered black edge on white is 128 in both outputs. Linear light
   gives 188 there, which thins dark text and lines and makes the PNG disagree with the SVG. Offer linear-light
   compositing later as a named option with its own expected images. Test transparent, opaque and overlapping
   marks against known values. Maintain paint order per tile. A solid run can use `Span<T>.Fill`. Benchmark
   [`Vector<T>`](https://learn.microsoft.com/en-us/dotnet/standard/simd) for blending and row conversion with
   a scalar fallback and a tail shorter than one vector. The [CI job without SIMD](../.github/workflows/ci.yml)
   covers the fallback.
4. **Bound storage.** Use a checked size and `IMemoryOwner<byte>` for an owned bitmap. Keep scratch
   edges, coverage and color in bounded row or tile buffers. An `ArrayPool<T>` rental can exceed
   the requested length. Slice and initialize the used region, return it in `finally` and never
   publish pooled padding. A PNG-only call can pass final rows directly to its encoder.

Follow [source-over compositing](https://www.w3.org/TR/compositing-1/) with explicit color space. Group opacity
applies once after compositing an isolated group. Multiplying child opacities individually changes overlaps. The
[reference check](drawing-typography-reference.fsx) gives two different expected pixels for this case, and the 128 and
188 for the half-covered edge. Require agreement between geometry and pixel output on positions and coverage. A viewer's
color interpolation or text rasterization can differ. Do not promise identical screenshots across SVG viewers.

### PNG encoding

Own the PNG framing and row filters. Take DEFLATE from the framework. Implement the encoder independently of shape
drawing. Accept final RGBA rows so both an owned bitmap and a streaming renderer can use it. Keep PNG framing, row
filtering and compression independently testable.

1. Start with non-interlaced RGBA8. Use `BinaryPrimitives` to write big-endian fields and
   `System.IO.Hashing.Crc32` over each chunk type and payload. Emit the numeric checksum in PNG
   byte order. Use `Stream` at the API boundary and bounded buffered writes internally.
2. Compare the five PNG row filters on flat fills, gradients, labels and scatter. Retain the
   previous unfiltered row. Include filter bytes in the compressed input. In the
   [dense scatter measurement](plotting-rendering.md#a-file-size-comparison) the Up filter won
   until the field filled and then lost, so choose by trial on each image.
3. Write one [zlib stream](https://www.rfc-editor.org/rfc/rfc1950) with the framework's
   `ZLibStream`, spanning bounded IDAT chunks. It uses the zlib inside the .NET runtime, which the
   [managed rule](drawing-typography-plan.md#the-dependency-boundary) allows, and it ran in the
   browser probe with no workload. The [reference](plotting-bitmap-reference.cs) shows the framing
   around it. Do not write or adopt a second DEFLATE. Test a bounded working set and
   incompressible rows. Never reset the compression state at a chunk boundary. Finish with IEND.
4. Verify with an independent decoder and published format fixtures. Check every channel, chunk checksum, filter,
   truncated output handling, non-seekable streams and cancellation. Track bytes, time and peak working storage
   separately. Compressed bytes can differ between runtime versions, so compare decoded pixels and never the file. The
   packages add no native codec or external executable.

## Delivery and verification

| Stage | Deliverable | Gate |
| --- | --- | --- |
| Geometry, first release | Paths, affine transforms, bounds, immutable subpictures and SVG | An unlabeled icon with a hole, nested clip and rotated copy exports without Typography or Raster. |
| Integration, first release | Text bridge, outlined SVG labels, report label and first two plots | Same glyph origins and clips in the SVG and in the raster prototype. Mutating input arrays and closing font streams leave the output unchanged. |
| Software rendering, second increment | Opaque spans, coverage, antialiased strokes, composition, pixel copy and PNG | Tiny reference pixels, transparent overlaps, seams between tiles, off-screen geometry, odd strides, cancellation and vector tails pass. Same glyph origins and clips at 1× and 2×. Compare decoded channels independently. |
| Later | Gradients, isolated groups, bitmap placement, mixed SVG, image resampling and path operations | Add each with a real consumer, a precision policy and a cost measurement. Defer SVG import, PDF and a general image processing framework. |

Separate the costs of recording, flattening, glyph reuse, coverage, compositing, SVG encoding and PNG compression.
Include repeated symbols, long clipped polylines, sparse and dense diagrams, opaque and translucent fills and a blank
background. Measure storage per vertex, allocations per picture, peak scratch bytes and repeated replay time. Require
deterministic command order across worker counts. Parallelize disjoint tiles only after measuring the scalar baseline.
