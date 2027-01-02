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
use `ToRectD` to move each line's ink bounds to its baseline. `IntersectsWith` then finds labels that cover each other,
and `Contains` says whether a label is inside the clip.

## A small recording API

| Type or operation | Behavior |
| --- | --- |
| `PointD`, `VectorD`, `SizeD`, `RectD` | Immutable double-precision values in logical coordinates. Subtracting one point from another gives a `VectorD`. `RectD` takes x, y, width and height, or a location and a size. `RectD.FromCorners` takes two opposite corners in any order, which suits a bar below zero or on a reversed axis. Reject non-finite inputs and negative sizes. |
| `Contains`, `IntersectsWith`, `RectD.Intersect`, `RectD.Union` | A point on the left or top edge is inside, and one on the right or bottom edge is not. A rectangle contains another whose edges touch its own. Rectangles intersect only if they share some area, so touching or having no width is not enough. `Intersect` then has no value. `Union` includes rectangles without an area. Clips and ink bounds follow the same rules. |
| `Affine2D` | A translation moves a point and leaves a vector unchanged. `first.Then(second)` applies `first`, then `second`. `CreateRotationDegrees` takes degrees, so quarter turns use exact sines and cosines. It and `CreateScale` also take a center that stays in place, apart from rounding. `TransformPoint` and `TransformVector` do the same as the two `Transform` overloads. `IsIdentity` compares exactly. Start from `Affine2D.Identity`. In C#, `default(Affine2D)` holds only zeros and has no inverse. |
| `Rgba32`, `Colors`, `Pen` | `Rgba32` holds three sRGB bytes and a separate alpha byte. `FromRgb` makes an opaque color. `ParseHex` and `ToHexString` use `#RRGGBB` for an opaque color and `#RRGGBBAA` for others. `Colors` gives named CSS colors. A pen holds color, width, join, cap, miter limit, an immutable array of dash lengths and a phase. An empty array gives a solid stroke. |
| `PathBuilder` → `Path2D` | Start each contour with a move, then add lines, quadratic or cubic curves and an optional close. The builder's fill rule applies to all contours. It is `NonZero` unless you give another. `AddRectangle` starts at the top left. `AddEllipse` and `AddCircle` start at the right and use eight cubic curves. All run clockwise on the page. For a circle of radius 300, the largest error is about 0.0013 units. |
| `Path2D.EnumerateSegments()` | Each command with a view of its points: one for a move or a line, two for a quadratic curve, three for a cubic one and none for a close. The point where a segment starts is left out. `Commands` and `Points` give the same data as two spans. Each command uses zero to three points. Even when the spans have the same length, `Points[i]` may belong to a different command than `Commands[i]`. A loop allocates nothing. |
| `PictureBuilder` → `Picture` | Ordered fills, strokes, polylines, symbol batches, clipped subpictures and text via an extension. `Build` snapshots the current state. Further edits cannot alter earlier pictures. |
| `DrawRectangle`, `DrawEllipse`, `FillEllipse`, `DrawCircle`, `FillCircle` | The same as drawing or filling a path that holds only that shape. An ellipse is given by the rectangle around it. A shape with no area fills nothing, and its outline shows as a line or as the cap of the pen. |
| `FillRectangles(rectangles, color)` | Fill many rectangles as one path to avoid seams. Overlaps receive the color once. Rectangles whose opposite edges round together contribute no ink or bounds. |
| `DrawPicture(picture, transform, clip)` | Place a picture inside another. The transform must pass `TryInvert`. The clip uses the child's coordinates and moves with the child. Without a clip, the child can show beyond its own page. |
| `DrawPart(picture, name)` | Draw the marks of another picture as if each had been drawn here, and remember their name. SVG output is the same as without the name. `MixedSvgWriter` finds the marks by it. |
| `Picture.Replay(sink)` | Send each mark to a `PictureSink` in paint order, with its item numbers and the transforms, clips, texts and names around it. A program can then draw the picture in [another way](drawing-reader/README.md). |
| `DrawSymbols(symbol, positions, fill, outline)` | Share one immutable `Path2D` across a batch. The builder copies the positions. Each copy gets its fill and optional outline before the next copy starts. A transparent fill leaves only the outline. |
| `FillNumberedPath`, `DrawNumberedSymbols` and `DrawNumberedPicture` | The same as the methods without `Numbered`, but also record what each contour, copy or picture shows, such as a row of data. Give one number for each. The output of every writer is the same as without them. |
| `SvgWriter.Write(picture, stream)` | Standalone SVG with stable ordering and IDs, glyph outlines and optional title and description. The stream stays open. |
| `MixedSvgWriter.Write(picture, stream, parts, scale)` | The same SVG with the named parts as embedded PNG images. It is in Drawing.Raster. |
| `Rasterizer.Render`, `RenderInto` and `PngWriter.Write` | Render the same `Picture` to an owned bitmap, a caller-supplied buffer or a PNG stream. |
| `Rasterizer.GetPixelSize(picture, scale)` | The width, height and bytes per row of the image, without rendering it. `GetRequiredByteCount(stride)` gives the length of the buffer for `RenderInto`. |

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
page.DrawPicture(chart, Affine2D.CreateTranslation(5, 5));
page.DrawPicture(chart, Affine2D.CreateRotationDegrees(90).Then(Affine2D.CreateTranslation(195, 5)));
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
page.DrawPicture(chart, Affine2D.CreateTranslation(5., 5.))
page.DrawPicture(chart, Affine2D.CreateRotationDegrees(90.).Then(Affine2D.CreateTranslation(195., 5.)))
let twice = page.Build()
```

The rotation sends (x, y) to (−y, x). After translation, the rotated page spans x = 105 to 195. The chart's ink bounds
span y = 9 to 81 before rotation, so the rotated ink bounds span x = 114 to 186.

### Bounds, clips and strokes

`Picture.Size` sets the page size. `Path2D.Bounds` measures a path, including turns between the ends of a curve.
`Picture.InkBounds` includes strokes and transforms. An empty picture has no bounds. A nonempty one can have bounds
even when no ink shows, for example when two contours cancel. A path with no area can still have a visible stroke.

Ink bounds allow for the longest corner the pen permits. Rounding two nearby points can change an angle and lengthen
a corner. The builder rounds bounds outward when scaling or moving a picture. Even a curve that extends less than
one step of a `double` beyond an endpoint needs room there, or a clip at that endpoint can discard the entire curve.

Drawing follows the [SVG painting rules](https://www.w3.org/TR/SVG2/painting.html) for fills, joins and dashes.
A fill closes each open contour. A stroke leaves its ends open. Dash phase restarts at each contour and continues
through clipping. A pen measures its immutable dash pattern once, counting two passes for an odd number of lengths.
Dash lengths and the phase are in logical units, whatever the width of the pen. `new Pen(pen)` copies a pen so that an
initializer can change some options.

### Text bridge

[`Axiotypic.Drawing.Text`](../drawing/src/Axiotypic.Drawing.Text/README.md) supplies `DrawText` for a positioned line.
With four arguments, it uses the start of the baseline as the anchor. Pass `TextAlignment` (`Left`, `Center` or `Right`)
to align the line's `Advance` (including trailing spaces) to the anchor, and `rotationDegrees` to turn it clockwise
about that anchor after alignment, in the same direction as `Affine2D`. `GetCenteredInkBaseline` finds the baseline that
centers `InkBounds` (with bearings, overhangs and descenders) on a point, or returns `null` when the line has no ink.
`ToRectD` translates the line's [`TextBounds`](typography.md#public-values) to a baseline. A space advances the pen
without painting. The [glyph placement contract](typography.md#coordinates-and-metrics) describes the change in
direction of the y axis.

The bridge caches a path per font face and glyph ID. The picture holds the paths, positions, color and original text.
Once recorded, it needs no font stream or parser. The SVG writer emits outlines. Respect the face's allowed uses.

## Output choices

### SVG

`SvgWriter.Write` requires a writable stream and leaves it open. It uses `XmlWriter` to escape text and writes a
standalone UTF-8 document with no scripts or external resources. Discard partial output after a write failure.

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
* Give an enlarged shape enough decimals for its largest copy. If the combined scale overflows, keep enough digits
  to recover even the smallest nonzero coordinate.
* Give a transform more decimals when it applies to points more than 10,000 units away, or when more than 20 transforms
  apply to one point.
* Give a stroke more decimals when neighboring points are less than 0.1 units apart. A pen turns with every segment,
  however short. Snap a point to its predecessor or the start of its contour if they are less than 0.0001 units
  apart. Reduce this distance in proportion to any enlargement.
* Keep extra digits when rounding a transform could collapse a picture to a line or reverse its orientation.
* Start with nine decimals for dash lengths and phase and add more for enlarged pictures. For page dimensions,
  stroke widths, dash lengths and phases below 0.001 in magnitude, keep at least three significant digits so a
  nonzero value stays nonzero.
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
  from its own origin after scaling, the writer shifts the origin and adjusts the transform. It chooses the origin on
  each axis separately, so one copy can determine x and another y. Copies still share one origin. A viewer can
  misplace a copy if two copies show distant parts of the same picture on the same axis.
* **Open clips.** A huge number is the way to leave one side of a clip open, but viewers lose a clip with such an edge.
  Move an edge closer when it is more than 10,000 units from the ink and also more than 10 times the size of the ink.
* **Deep nesting.** The writer uses explicit stacks to plan and write nested pictures. Some viewers reject files with
  more than 256 nested elements. The writer omits groups without a transform, clip or title and turns off indentation
  above 64 levels of nesting so file size grows linearly with depth.
* **Extreme scales.** Leave these to the caller. Chromium, resvg and CairoSVG drew every mark that was tried when each
  nested picture was drawn at between 1/4000 and 500 times its size, and lay within 100,000 units of the page. Beyond
  that, at least one of them lost or misplaced marks.

The writer draws labels as outlines. It defines each glyph once per font face and glyph ID in font units, then
scales the group for each size. The viewer needs no font and cannot select the outlines as text.

Each label's title retains the original string, including spaces and hidden characters. The writer replaces
characters that XML forbids with U+FFFD. It appends each distinct resulting string to the document description once,
in paint order, after the caller's description.

### SVG with bitmaps for dense parts

A dense part can make an SVG file large and slow to open. `MixedSvgWriter` in Drawing.Raster draws chosen parts as
transparent PNG images and leaves the rest as vectors. Drawing itself needs no rasterizer. The caller names the marks
with `DrawPart` and then chooses the names and a resolution. The
[package README](../drawing/src/Axiotypic.Drawing.Raster/README.md#put-a-dense-part-in-an-svg-file-as-a-bitmap) has
examples in C# and F#.

* **Names leave the vector file alone.** `DrawPart` copies the recorded steps into the page. Nesting the part as a
  picture of its own could renumber the shapes and change the bytes of files that need no bitmap.
* **Order.** An image takes the place of one unbroken run of selected marks. Every mark is painted over the ones before
  it, so painting a run on a transparent image first gives the same colors apart from rounding. A mark in between splits
  the run into two images.
* **Extent.** An image covers the ink of its marks where the page and the clips let it show. A mark that sticks out
  over the edge of a plot therefore stays whole. Clips remain vectors around the image. The image has a margin of
  at least a pixel on every side, unless that would make it too large. If it ended on the edge of a clip, a viewer
  could smooth that edge twice and leave a pale line.
* **Pixels.** The edges of an image lie between pixels of the page, also when a nested picture starts partway across
  one or is mirrored or enlarged. Showing the page at the chosen scale then needs no blending. If four units
  have a whole number of pixels, the edges also lie at multiples of four units. These are whole screen pixels when the
  page is shown at 100, 125, 150, 175 or 200 percent, which avoids a shift by part of a pixel. This does not hold for
  pictures that are slanted, turned by anything but quarter turns or drawn in several places. An enlarged picture gets
  more pixels, separately across and down. Copies share one image, which has enough for the largest copy that shows. With
  more than 4,096 different copies, or 65,536 of all pictures together, it can have more than any of them needs.
* **Text.** The description of the file keeps the text of labels that become pixels.

The [tests](../drawing/test/Axiotypic.Drawing.Tests/MixedSvgWriterTests.cs) compare the page with a rendering of the
whole picture at two scales. A color channel can differ by one level of 255 for each separately drawn layer. Pixels that
the edge of a clip cuts in two are left out. The rasterizer clips each mark there, and SVG clips the finished image, so
overlapping translucent marks add up differently.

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

Each positive scaled dimension rounds up to a whole pixel. A bitmap can have up to 65,536 pixels per axis and
64 million pixels in total. The renderer checks dimensions and buffer sizes before drawing. Each row holds straight
RGBA8 in sRGB, starting at the top of the image. A fully transparent pixel has four zero bytes.

Use `Rasterizer.RenderInto` to draw directly into an existing buffer. Both that method and `CopyPixelsTo` require
`stride >= 4 * width` and at least `(height - 1) * stride + 4 * width` bytes. `Rasterizer.GetPixelSize` calculates both
before you allocate the buffer. Both methods leave padding untouched. A bitmap owns its buffer until disposal. Finish
reading any row spans before disposing it. Both writers leave streams open. Discard partial output after an error or
cancellation.

An image with too many pixels throws `ArgumentOutOfRangeException`. A picture that needs too much geometry or work, or that
cannot be drawn, throws `RasterizationException`. Its `Reason`
[says what to change](../drawing/src/Axiotypic.Drawing.Raster/README.md#handle-a-picture-that-cannot-be-rendered).

### Geometry and pixels

1. **Prepare paths.** The renderer composes transforms in double precision. It subdivides curves until the estimated
   error is at most 0.01 pixel, subject to a depth limit. It expands strokes in path coordinates before applying the
   transform so a nonuniform scale also changes the caps and joins. Along a curve, it leaves out the edges inside the
   stroke where that changes no sample. Copies of a symbol share the prepared edges.
2. **Generate coverage.** Each pixel has eight scanlines with eight samples across. On each scanline, the renderer
   intersects the clips, puts the edge crossings in order and applies the path's nonzero or even-odd fill rule. It sorts
   a few crossings. For many, as in a dense line, it adds up the crossings at each sample, which gives the same spans in
   less time. It clamps intersections to the visible range before converting them to integer indices.
3. **Composite.** The renderer multiplies opacity by coverage and blends premultiplied colors in paint order using
   [source-over](https://www.w3.org/TR/compositing-1/) in encoded sRGB. A half-covered black edge on white gives 128.
   Linear light gives 188 for the same edge, as the [reference check](drawing-typography-reference.fsx) shows.
4. **Bound storage and work.** The renderer replays prepared marks in bands with up to 4 MiB of color data. Geometry
   and scanline buffers use additional memory. The [renderer limits](../drawing/src/Axiotypic.Drawing.Raster/README.md#scope-and-limits)
   bound nesting, marks, edges, dash boundaries and work during preparation and replay.

### PNG encoding

`PngWriter.Write` sends each completed row to the encoder. `WriteBitmap` reads rows from an existing bitmap.
Both produce non-interlaced RGBA8 with an sRGB chunk. Each chunk carries a big-endian CRC over its type and data.

For each row, the encoder chooses the PNG filter with the smallest sum of absolute signed residuals. It keeps the
previous unfiltered row for the predictors. The filter byte and filtered data go into one
[zlib stream](https://www.rfc-editor.org/rfc/rfc1950) through the framework's `ZLibStream`. IDAT chunks carry up to
32 KiB each. Compression continues across chunk boundaries and ends before IEND.

The [PNG tests](../drawing/test/Axiotypic.Drawing.Tests/PngWriterTests.cs) check chunk order, checksums and every
decoded channel. Compressed bytes can differ between runtime versions. The tests also cover non-seekable streams,
cancellation and failures while writing.

### PDF

Defer a PDF writer. Callers who need PDF can convert the SVG themselves, for example with a browser. The library does not
do this for them, because [the plan](drawing-typography-plan.md) rules out starting a browser or a helper process. A
trial conversion kept the vectors, the clips and the transparency. Reconsider when a caller has to write PDF in .NET
without a browser, or needs selectable text, tags for screen readers or PDF/A. Converting our outlined labels gave no
selectable text.

A throwaway writer of 143 lines tested the alternative in December 2026. It replayed the recorded steps of one picture
with two translucent point layers, a line between them, a clip, a turned copy, a dashed line, an even-odd fill and an
outlined label. Poppler 24.02 with its two renderers, PDFium and MuPDF drew the file at 192 and 384 pixels per inch.
Each result was compared with our rasterizer. The limits were set first: at most 3 levels of 255 in flat areas and a
mean difference of at most 2. A second version of the picture had one point layer as an embedded transparent image.

A pixel counts as flat if our rasterizer gives the same color to it and to every pixel up to two rows or columns away.
This leaves out edges, which each renderer smooths in its own way. Flat pixels make up 85% of the smaller page and 91% of
the larger one. The percentages below are shares of these flat pixels. All figures with an image use the writer for SVG
with bitmaps at commit `5f82a2e5b` of [#1702](https://github.com/axiotypic/axiotypic-dotnet/pull/1702).

| Feature | Result |
| --- | --- |
| Paths, strokes, dashes, clips, transparency | All four renderers stayed within 2 levels in flat areas. Quadratic curves have to become cubic ones. |
| Repeated symbols and pictures | Forms, which PDF can draw many times, hold each shape once. |
| Outlined labels | The shapes are right. Neither PDFium, MuPDF nor `pdftotext` found the original text, although the file recorded it beside the outlines. For reliable search and selection, write the labels as PDF text that readers can map to Unicode. Embed the font to preserve their appearance. |
| Images with transparency | PDF stores color and transparency apart, and viewers can smooth them apart. Our transparent pixels are black, which darkened edges by up to 33 levels. Copying visible colors a few pixels outward reduced this to 6 levels, in at most 0.004% of the flat pixels. That still misses the limit in three of the four renderers. |

The PDF that Chromium made from the vector SVG met the same limits. With an image in the SVG, flat areas differed by up
to 14 levels, and at most 0.06% of the flat pixels were over the limit.

The sizes and times below are for the [dense scatter plot](../plot/benchmarks/Cancellation.md) with an opacity of 0.3 on
a 640 by 480 page. The last row draws the points as one embedded image with 300 pixels per inch. It comes from a later run
on the same machine. Times are medians of five runs on 4 virtual CPUs of an Intel Xeon at 2.10 GHz with Linux and .NET
11.0.1. The conversion excludes starting Chromium and loading the SVG.

| Points | SVG | SVG, gzip | Trial PDF | PDF from Chromium | Write SVG | Write trial PDF | Convert |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1,000 | 71 KB | 12 KB | 13 KB | 18 KB | 2.5 ms | 4.3 ms | 9 ms |
| 10,000 | 589 KB | 83 KB | 49 KB | 117 KB | 2.6 ms | 8.1 ms | 60 ms |
| 100,000 | 5,775 KB | 679 KB | 406 KB | 1,046 KB | 27 ms | 67 ms | 542 ms |
| 100,000 as an image | 61 KB | 36 KB | 45 KB | 49 KB | 848 ms | 996 ms | 51 ms |

Our own writer would give smaller files and need no browser. It would also be a third output format to test in several
viewers. It needs no package, because .NET has the compression. The trial leaves out checks for extreme scales, streaming,
document properties for accessibility, color profiles and real text.

Existing libraries do not avoid that work. In December 2026, PDFsharp 6.5.1 listed the AGPL as its license. Its versions
up to 6.2.4 list the MIT license, and we did not try them. SkiaSharp 4.159.0 brought native libraries. This family
[allows no native packages](drawing-typography-plan.md).

## Delivery and verification

| Area | Checks |
| --- | --- |
| Recording and SVG | An icon with a hole, a nested clip and a rotated copy exports without Typography or Raster. A shared picture has one definition. |
| Text | Labels keep their glyph positions, original text and clips. A picture remains usable after the font stream closes. |
| Software rendering | Compare coverage and decoded channels independently. Check overlaps, band boundaries, off-screen geometry, padded rows and cancellation. |

The [scatter benchmark](../drawing/benchmarks/Scatter.cs) checks all 960,000 pixels and measures recording, rendering
and PNG encoding separately. The [line benchmark](../drawing/benchmarks/DenseLines.cs) times jagged lines with up to
100,000 values. The SVG benchmarks measure writing a
[path with up to one million points](../drawing/benchmarks/Axiotypic.Drawing.Benchmarks/DrawingBenchmarks.cs)
and a [rectangle on its own or repeated 10,000 times](../drawing/benchmarks/Axiotypic.Drawing.Benchmarks/SvgPictureBenchmarks.cs).

Gradients, isolated groups, bitmap placement, image resampling and path operations remain possible extensions.
Each needs a concrete use, a precision policy and a cost measurement.
