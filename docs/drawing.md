# Drawing in managed .NET

**Design proposal.** `Axiotypic.Drawing` records 2D graphics once for replay at different sizes.
A picture can be a small reusable symbol, an illustration or a complete page. It contains no
series, axes, windows, application callbacks or platform handles. See the
[family plan](drawing-typography-plan.md) for package boundaries and the reuse assessment.

## A standalone drawing

These are proposed APIs. Given a [Typography](typography.md) `TextStyle` with an explicit face,
draw a report label. The name starts on the left. The value ends at x = 288 by its typographic
advance. Both sit on the same baseline. The builder records commands immediately.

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

The example checks spacing between advances. For italic or accented text also test translated ink
bounds against the clip and each other. The report decides whether to wrap, shorten or reject a
label. Drawing has no opinion on that choice.

## A small recording API

| Type or operation | Contract to test |
| --- | --- |
| `PointD`, `VectorD`, `SizeD`, `RectD` | Immutable double-precision values in logical coordinates. Subtracting one point from another gives a `VectorD`. `RectD` takes x, y, width and height. `RectD.FromCorners` takes two opposite corners in any order, which suits a bar below zero or on a reversed axis. Reject non-finite inputs and negative sizes. |
| `Affine2D` | A translation moves a point and leaves a vector unchanged. `first.Then(second)` applies `first`, then `second`. `RotationDegrees` takes degrees, so quarter turns are exact. Start from `Affine2D.Identity`. In C#, `default(Affine2D)` holds only zeros and has no inverse. |
| `Rgba32`, `Colors`, `Pen` | `Rgba32` holds four sRGB bytes in RGBA order, with straight alpha. `Colors` is a short list of names with their CSS values. A pen carries color, width, join, cap, miter limit and an optional copied dash pattern with phase. Start with solids. |
| `PathBuilder` → `Path2D` | Move, line, quadratic, cubic and close. `AddEllipse` adds eight cubic curves, which miss a circle of radius 300 by 0.0013 units. Multiple contours, each started by a move, a fill rule given to the builder and deterministic treatment of open paths. Preserve curves until a renderer needs edges. |
| `PictureBuilder` → `Picture` | Ordered fills, strokes, polylines, symbol batches, clipped subpictures and text via an extension. `Build` snapshots the current state. Further edits cannot alter earlier pictures. |
| `FillRectangles(rectangles, color)` | Fill many rectangles as one path. A browser smooths the edges of each shape separately, so a faint line can show between two shapes that meet partway across a pixel. |
| `DrawPicture(picture, transform, clip)` | Nest a frozen picture at an affine transform. Reject a transform that has no inverse. State changes stay local. Define a child clip in child coordinates and intersect with the parent clip after transformation. With no clip, the child shows even beyond its own page. |
| `DrawSymbols(symbol, positions, fill, outline)` | Store one immutable `Path2D` and a copied run of positions. Each batch has one fill and an optional outline. Finish each copy, fill and outline, before the next. A transparent fill leaves only the outline. Add overloads with a color or size for each point later. Support arrays and synchronous span overloads. Avoid one managed object per marker. |
| `SvgWriter.Write(picture, stream)` | Standalone vector output. Stable ordering and IDs, exact outlines, and a title and description. Text elements can come later. |
| `Rasterizer.Render`, `RenderInto` and `PngWriter.Write` | Second increment. Separate the owned bitmap, caller-supplied destination and encoded stream use cases. All consume the same `Picture`. |

Use a top-left origin, x to the right, y down, and 96 logical units per inch for physical export.
Map a point through the child transform and then its parent. Test a translation followed by a scale
against the reverse order. A positive quarter turn sends a rightward vector down. Expose
`TryInvert` for point queries and fail for singular transforms. Keep logical dimensions independent
of the pixel scale. A print output six inches wide at 300 pixels per inch needs 1800 pixels.

Build paths from contiguous command and coordinate buffers. Give public callers normal array and
span overloads, distinct names for scalar and batch operations and one unambiguous constructor for
each common shape. F# callers can build reusable values with ordinary functions. Compile both
consumer suites in every release. Add an F# composition module when examples identify repeated
boilerplate. Builder methods return nothing, so F# can call one on each line without discarding a
result. A method that takes a span has an overload that takes an array, because F# does not convert an array written
inside the call to a span. Keep the mutable builder local and single-threaded. Frozen pictures are shareable
across threads. Never retain a borrowed span or invoke caller code during replay.

The library has the geometry, transform, path, color, pen and picture types and the SVG writer.
[`Axiotypic.Drawing.Text`](../drawing/src/Axiotypic.Drawing.Text/README.md) has the text bridge.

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

The rotation sends (x, y) to (−y, x), so the turned copy covers x from 105 to 195.

### Bounds, clips and strokes

Distinguish the layout extent of a picture, its geometric bounds and conservative ink bounds.
Return bounds as `RectD?`, with no value when nothing is painted. A zero rectangle at the origin
would stretch any bounds that it is combined with to the corner of the page.
Include curve extrema between endpoints. Stroke bounds account for caps, joins, miter limits and
transforms. They allow for the longest corner that the miter limit permits and do not measure the angles. Where
points are close together, a writer that rounds them can change an angle and draw a longer corner than the exact
points would. Cull only if the conservative bound misses the clip. A zero-area fill can still have a
visible stroke. Convert very large off-screen segments to a bounded device representation before
indexing pixels.

Use [SVG painting rules](https://www.w3.org/TR/SVG2/painting.html) as the reference for fill rules,
joins and dashes. Close open subpaths for filling while preserving open stroke ends. Restart dash
phase at a new subpath and preserve it through clipping. Test a self-intersection and nested contours
under even-odd and nonzero fill. Start with rectangular clips. Arbitrary polygon intersection can
wait for a concrete use such as cutting a diagram shape into regions.

### Text bridge

`Axiotypic.Drawing.Text` supplies `DrawText` for a positioned line. Use the first baseline origin
as the anchor. Typography cannot return a `RectD`, so its ink bounds arrive as a
[`TextBounds`](typography.md#public-values) and the bridge converts them. Resolve each distinct
font instance and glyph once into a local path definition. Record placements, original text,
styling and accessible labels alongside the geometry. A space advances the pen without painting.
The [glyph placement contract](typography.md#coordinates-and-metrics) handles the y-axis change.
Neither exporter remeasures glyphs.

Keep the frozen picture independent of the original parser, font stream and caches. Give repeated
glyphs one path definition per picture or shared immutable subpicture. A picture containing glyph
geometry still works after its font source is closed. The vector output policy determines whether
to emit the outlines or request text rendering in the viewer. Respect the face's allowed uses.

## Output choices

### SVG

Use `XmlWriter` with escaped content, stable identifiers, a view box, clips, title and description.
Reuse symbol definitions and keep output free of scripts and external resources.

Define each symbol shape, clip and repeated picture once, and refer to it wherever it is used. A picture that is doubled
sixty times then makes a small file. A shape or a picture counts as the same only when it is the same object, so keep
one and reuse it. Clips are the same when their numbers in the file are.

Name the definitions `symbol1`, `clip1` and `picture1`, and count up. Each picture comes before the pictures inside it,
and the symbols and clips follow the order of the pictures that use them. Two files can use the same names, so a web
page that holds both should give each its own `img` element. That element hides the title and description in the file,
so the page needs its own `alt` text. An option for a prefix can come with the first caller that puts several files
straight into one page.

Write numbers in the invariant culture with `TryFormat`, by these rules.

* Use three decimals for a position or a length, and nine for each number of a transform. With three decimals for
  the factors, the far corner of a rotated 1200 × 800 group would move by up to 1 unit.
* Give a shape that is drawn enlarged more decimals, so that enlarging it does not enlarge the
  rounding error on the page. A shape that is drawn at several sizes gets enough for the largest.
* Give a transform more decimals when it applies to points more than 10,000 units away, or when more than 20 transforms
  apply to one point.
* Give a stroke more decimals when neighboring points are less than 0.1 units apart. A pen turns with every segment,
  however short, and rounding would turn a short one. Join points that are within 0.0001 units of each other.
* Use nine decimals for the lengths of dashes, because the pattern repeats and its error adds up.
* Round a miter limit up, so that a corner that just meets it keeps its point. Write no limit above 10,000, because
  some viewers then leave out the whole line.
* Never put a minus sign on zero. .NET writes a tiny negative number as `-0.000`.
* Use exact values for quarter turns in place of sine and cosine.

A symbol and its position are each up to 0.0007 units out. Joining points and all the transforms together add less than
0.0006. Every point that shows is therefore within 0.002 units of its exact place on the page. A point that a clip hides
can be further out. The rules remove the last-digit differences between platforms except for a value on a rounding
boundary.

Correct numbers are not enough, because viewers have limits.

* **Distant pictures.** Browsers hold numbers in single precision. A mark recorded at 1,790,000,000 units, which is a
  date in seconds, would move by up to 64 units. When the part of a nested picture that shows is more than 10,000 units
  from its own origin, measure the picture from a point near that part and correct its transform. Copies of one picture
  share that point. A browser can therefore still misplace one of two copies that show distant parts of the same
  picture.
* **Open clips.** A huge number is the way to leave one side of a clip open, but viewers lose a clip with such an edge.
  Move an edge closer when it is more than 10,000 units from the ink and also more than 10 times the size of the ink.
* **Deep nesting.** Some viewers open no file with more than 256 elements inside each other. Leave out a group with no
  transform and no clip.
* **Extreme scales.** Leave these to the caller. Chromium, resvg and CairoSVG drew every mark that was tried when each
  nested picture was drawn at between 1/4000 and 500 times its size, and lay within 100,000 units of the page. Beyond
  that, at least one of them lost or misplaced marks.

The writer carries labels as outlines. Two other ways can come later.

* **Outlines** are the default. They use the recorded paths and placements, with one definition for
  each distinct glyph. A glyph stays in font units, and its group is scaled, so one definition
  serves every size. Put the original string in a title on each label's group, and in the
  description of the document. The description lists each different string once, in paint order,
  after the caller's own. Write U+FFFD for a character that XML does not allow. The figure then
  looks the same in every viewer, needs no font on the reader's machine and matches the later
  bitmap. A viewer's find command will not match an outlined label, and the file can be larger.
* **Text elements**, later, can be an option. They use [SVG text](https://www.w3.org/TR/SVG2/text.html)
  with the original string and direction. The label stays selectable, but the viewer picks the
  font and shapes it again, so widths and line ends can differ from the layout. Name a font family
  the caller supplies. Reject the option when the picture needs exact appearance.
* **Mixed output**, later, accepts already rendered image data for selected groups. Let the caller
  or Raster package coordinate the two writers. SVG must remain usable without a rasterizer.

### Bitmaps

Bitmaps arrive in the increment after the first SVG release. The contract is set out now because
the same picture must serve both writers.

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

Round each positive scaled dimension up once. Reject zero area for a bitmap, invalid scale,
overflow and excess memory before renting a buffer. Output rows are top to bottom with straight
RGBA8 in sRGB. With positive stride in bytes, require `stride >= 4 * width` and at least
`(height - 1) * stride + 4 * width` bytes. Use checked arithmetic. Do not read or write caller
padding. Specify transparent black when alpha is zero. For a solid background, composite before
quantizing. Keep streams open. A partial write on cancellation must be reported.

The owned bitmap provides synchronous read-only row access until disposal. Offer `RenderInto`
for applications that already own the destination. A PNG writer can process bands of rows without
an entire image buffer. The [dense plot comparison](plotting-rendering.md#a-file-size-comparison)
gives a starting workload.

### Geometry and pixels

1. **Prepare paths.** Use double precision for logical coordinates. Store move, line, quadratic,
   cubic and close commands in contiguous buffers with offsets per path. Use `ReadOnlySpan<T>`
   during traversal. Compose device transforms with
   `Matrix3x2` and `Vector2` where single precision meets the pixel error budget. Keep a double
   path for large offsets. Clip before converting extreme values to integer pixel indices.
2. **Generate coverage.** Start with spans of opaque rectangles, discs for points and stroked
   polylines. Expand strokes into outlines with explicit caps, joins and a miter limit. Flatten
   curves adaptively in device space with a depth limit. Fill contours by scanline with a consistent
   half-open edge rule and nonzero winding. Include holes in glyphs. Validate antialiasing against
   a slow supersampled reference on small fixtures. Avoid a full supersampled image for large plots.
3. **Composite.** Multiply coverage by opacity and apply source-over on premultiplied components
   in encoded sRGB. SVG viewers blend this way by default, so a half-covered black edge on white
   is 128 in both outputs. Linear light gives 188 there, which thins dark text and lines and
   makes the PNG disagree with the SVG. Offer linear-light compositing later as a named option
   with its own expected images. Test transparent, opaque and
   overlapping marks against known values. Maintain paint order per tile. A solid run can use
   `Span<T>.Fill`. Benchmark [`Vector<T>`](https://learn.microsoft.com/en-us/dotnet/standard/simd)
   for blending and row conversion with a scalar fallback and a tail shorter than one vector. The
   [CI job without SIMD](../.github/workflows/ci.yml) covers the fallback.
4. **Bound storage.** Use a checked size and `IMemoryOwner<byte>` for an owned bitmap. Keep scratch
   edges, coverage and color in bounded row or tile buffers. An `ArrayPool<T>` rental can exceed
   the requested length. Slice and initialize the used region, return it in `finally` and never
   publish pooled padding. A PNG-only call can pass final rows directly to its encoder.

Follow [source-over compositing](https://www.w3.org/TR/compositing-1/) with explicit color space.
Group opacity applies once after compositing an isolated group. Multiplying child opacities
individually changes overlaps. The [reference check](drawing-typography-reference.fsx) gives two
different expected pixels for this case, and the 128 and 188 for the half-covered edge. Require
agreement between geometry and pixel output on positions and coverage. A viewer's color interpolation or text rasterization
can differ. Do not promise identical screenshots across SVG viewers.

### PNG encoding

Own the PNG framing and row filters. Take DEFLATE from the framework. Implement the encoder
independently of shape drawing. Accept final RGBA rows so both an owned
bitmap and a streaming renderer can use it. Keep PNG framing, row filtering and compression
independently testable.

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
4. Verify with an independent decoder and published format fixtures. Check every channel, chunk
   checksum, filter, truncated output handling, non-seekable streams and cancellation. Track bytes,
   time and peak working storage separately. Compressed bytes can differ between runtime versions,
   so compare decoded pixels and never the file. The packages add no native codec or external
   executable.

## Delivery and verification

| Stage | Deliverable | Gate |
| --- | --- | --- |
| Geometry, first release | Paths, affine transforms, bounds, immutable subpictures and SVG | An unlabeled icon with a hole, nested clip and rotated copy exports without Typography or Raster. |
| Integration, first release | Text bridge, outlined SVG labels, report label and first two plots | Same glyph origins and clips in the SVG and in the raster prototype. Mutating input arrays and closing font streams leave the output unchanged. |
| Software rendering, second increment | Opaque spans, coverage, antialiased strokes, composition, pixel copy and PNG | Tiny reference pixels, transparent overlaps, seams between tiles, off-screen geometry, odd strides, cancellation and vector tails pass. Same glyph origins and clips at 1× and 2×. Compare decoded channels independently. |
| Later | Gradients, isolated groups, bitmap placement, mixed SVG, image resampling and path operations | Add each with a real consumer, a precision policy and a cost measurement. Defer SVG import, PDF and a general image processing framework. |

Separate the costs of recording, flattening, glyph reuse, coverage, compositing, SVG encoding and
PNG compression. Include repeated symbols, long clipped polylines, sparse and dense diagrams,
opaque and translucent fills and a blank background. Measure storage per vertex, allocations per
picture, peak scratch bytes and repeated replay time. Require deterministic command order across
worker counts. Parallelize disjoint tiles only after measuring the scalar baseline.
