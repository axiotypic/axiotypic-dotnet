# Axiotypic.Drawing.Raster

Render an [Axiotypic.Drawing](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing/README.md)
picture to pixels or PNG using .NET. Install `Axiotypic.Drawing.Raster` to get the renderer and Drawing.
It needs no text or font package. For SVG alone, install `Axiotypic.Drawing`.

## Write a picture

Use the same picture for several sizes. The scale is pixels per logical unit. At scale 2 this example writes a
160 × 80 image. Both writers leave the stream open. Use `WriteBitmap` if you already have a rendered bitmap.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

var builder = new PictureBuilder(new SizeD(80, 40));
builder.FillRectangle(new RectD(10, 5, 60, 30), Colors.SteelBlue);
var picture = builder.Build();

using var file = File.Create("bar.png");
PngWriter.Write(picture, file, scale: 2);

using var bitmap = Rasterizer.Render(picture, background: Colors.White);
ReadOnlySpan<byte> top = bitmap.GetRowSpan(0);
int stride = bitmap.RowBytes;
var buffer = new byte[stride * bitmap.Height];
bitmap.CopyPixelsTo(buffer, stride);
```

```fsharp
open System
open System.IO
open Axiotypic.Drawing
open Axiotypic.Drawing.Raster

let builder = PictureBuilder(SizeD(80., 40.))
builder.FillRectangle(RectD(10., 5., 60., 30.), Colors.SteelBlue)
let picture = builder.Build()

let export (file: Stream) =
    PngWriter.Write(picture, file, scale = 2)
    use bitmap = Rasterizer.Render(picture, background = Colors.White)
    let stride = bitmap.RowBytes
    let buffer = Array.zeroCreate<byte> (stride * bitmap.Height)
    bitmap.CopyPixelsTo(buffer.AsSpan(), stride)
    buffer
```

## Render into your own buffer

`GetPixelSize` gives the size of the image without rendering it. Allocate a buffer once and reuse it for every picture of
that size.

```csharp
var size = Rasterizer.GetPixelSize(picture, scale: 2); // 160 × 80 pixels
int rowStride = size.RowBytes; // or more, to leave padding after each row
var pixels = new byte[size.GetRequiredByteCount(rowStride)];
Rasterizer.RenderInto(picture, pixels, rowStride, scale: 2);
```

```fsharp
let size = Rasterizer.GetPixelSize(picture, scale = 2) // 160 × 80 pixels
let rowStride = size.RowBytes // or more, to leave padding after each row
let pixels = Array.zeroCreate<byte> (size.GetRequiredByteCount rowStride)
Rasterizer.RenderInto(picture, pixels.AsSpan(), rowStride, scale = 2)
```

- **What it checks.** An invalid scale and an empty or oversized page throw the same `ArgumentOutOfRangeException` as
  `Render`. A valid size does not promise that rendering succeeds, because the picture can still exceed one of the
  [other limits](#scope-and-limits).
- **Length.** The last row needs no padding, so the buffer needs `(Height - 1) * stride + RowBytes` bytes.
  `GetRequiredByteCount` throws `ArgumentOutOfRangeException` if the stride is less than `RowBytes`, or if the total is
  more than `int.MaxValue`, the most that a span can hold.

## Put a dense part in an SVG file as a bitmap

Thousands of marks can make an SVG file large and slow to open. Draw them with `DrawPart` and give them a name. Then
`MixedSvgWriter` embeds that part as a transparent PNG and keeps everything else as vectors, in the same order.

```csharp
var dots = new PathBuilder();
dots.AddEllipse(new PointD(0, 0), 2, 2);
var positions = new PointD[20_000];
for (int i = 0; i < positions.Length; i++)
    positions[i] = new PointD(300.0 * i / positions.Length, 100 + 80 * Math.Sin(i));

var cloud = new PictureBuilder(new SizeD(300, 200));
cloud.DrawSymbols(dots.Build(), positions, new Rgba32(70, 130, 180, 80));

var page = new PictureBuilder(new SizeD(300, 200));
page.DrawPart(cloud.Build(), "cloud");
page.DrawLine(new PointD(0, 100), new PointD(300, 100), new Pen(Colors.Black, 1));

using var mixed = File.Create("cloud.svg");
MixedSvgWriter.Write(page.Build(), mixed, ["cloud"], scale: 3.125);
```

```fsharp
let dots = PathBuilder()
dots.AddEllipse(PointD(0., 0.), 2., 2.)
let positions = Array.init 20_000 (fun i -> PointD(300. * float i / 20_000., 100. + 80. * sin (float i)))

let cloud = PictureBuilder(SizeD(300., 200.))
cloud.DrawSymbols(dots.Build(), positions, Rgba32(70uy, 130uy, 180uy, 80uy))

let page = PictureBuilder(SizeD(300., 200.))
page.DrawPart(cloud.Build(), "cloud")
page.DrawLine(PointD(0., 100.), PointD(300., 100.), Pen(Colors.Black, 1.))

let saveMixed () =
    use mixed = File.Create "cloud.svg"
    MixedSvgWriter.Write(page.Build(), mixed, [ "cloud" ], scale = 3.125)
```

- **Resolution.** The scale is pixels per logical unit, and a logical inch is 96 units. The value 3.125 gives 300 pixels
  per inch. Zooming in further shows the pixels.
- **When it helps.** Compare the two files. A bitmap of a few hundred marks is usually larger than the marks. Text
  encoding makes the PNG a third larger in the file. Rendering also takes longer than writing vectors.
- **Names.** A name selects every part that has it, including those in nested pictures. An unknown name throws
  `ArgumentException`. With no names, the file is the same as from `SvgWriter`.
- **Images.** Each one covers the visible marks and usually a small margin. Adjacent selected parts in the same picture
  share one image. Copies of a nested picture share its images, sized for the largest visible copy on each axis.
- **Labels.** The SVG description retains the text of labels turned into pixels. Remove sensitive text before drawing.
- **Limits.** The [limits below](#scope-and-limits) apply to each image. All images are ready before writing starts, so
  a part that exceeds a limit leaves the stream untouched. Cancellation stops the search for parts and preparation of
  the images. Once writing starts, it runs to completion unless the stream fails.
- **Large images.** Programs that read SVG with libxml2 at its default settings reject a PNG of about 7.5 MB or more,
  because its encoded text passes 10 million characters. Lower the scale for them.

## Read the pixels

Each row contains red, green, blue and alpha bytes in that order, from left to right. Row zero is at the top.
A transparent pixel is all zeros. Colors are straight sRGB. Rendering blends premultiplied colors in encoded sRGB
and rounds only after applying the background, which defaults to transparent.

- The bitmap returned by `Render` owns its buffer. Dispose it after the last use of its read-only row spans.
- To draw directly into your buffer, call `Rasterizer.RenderInto(picture, buffer, stride)` in C# or
  `Rasterizer.RenderInto(picture, buffer.AsSpan(), stride)` in F#. Both `RenderInto` and `CopyPixelsTo`
  leave padding alone. [Get the length of the buffer](#render-into-your-own-buffer) from `GetPixelSize`.
- `PngWriter.Write` renders in bands using up to 4 MiB for the color buffer. It writes non-interlaced RGBA8 PNG
  with adaptive filters and a single zlib stream across data chunks of at most 32 KiB. Storage for paths, marks,
  coverage and compression is separate.
- Cancellation throws `OperationCanceledException`. Discard partial rows or files after any failure.

## Handle a picture that cannot be rendered

`Render`, `RenderInto`, `PngWriter.Write` and `MixedSvgWriter.Write` throw `RasterizationException` if a picture needs
too much geometry or work, or has geometry that they cannot draw. Its `Reason` says which, and its `Limit` gives the
number if there is a fixed one. Test the reason and never the message. An image with too many pixels is different. It
throws `ArgumentOutOfRangeException`.

This example tries again at scale 1, but only for two reasons where fewer pixels can help. The second attempt can fail too.
Each attempt writes to its own stream, so no partial file is left behind.

```csharp
static byte[] EncodePng(Picture picture, double scale)
{
    try
    {
        return Encode(picture, scale);
    }
    catch (RasterizationException error) when (scale > 1 && error.Reason
        is RasterizationFailureReason.TooMuchScanlineWork or RasterizationFailureReason.TooManySteps)
    {
        return Encode(picture, 1);
    }

    static byte[] Encode(Picture picture, double scale)
    {
        using var output = new MemoryStream();
        PngWriter.Write(picture, output, scale);
        return output.ToArray();
    }
}
```

```fsharp
let encodePng (picture: Picture) scale =
    let encode scale =
        use output = new MemoryStream()
        PngWriter.Write(picture, output, scale)
        output.ToArray()

    try
        encode scale
    with :? RasterizationException as error when
        scale > 1.
        && (error.Reason = RasterizationFailureReason.TooMuchScanlineWork
            || error.Reason = RasterizationFailureReason.TooManySteps) ->
        encode 1.
```

| Reason | Limit | What to change | Can a lower scale help? |
| --- | --- | --- | --- |
| `TooManySteps` | 16 million steps | Draw fewer points or marks | Sometimes |
| `TooManyEdges` | 2 million nonhorizontal edges | Draw fewer points, or use longer dashes | Sometimes, if there are curves or rounded corners |
| `TooMuchScanlineWork` | 1 billion edges, clips, scanlines and pixels | Draw fewer marks over each other, or use simpler outlines | Often |
| `TooManyMarks` | 1 million marks, counting each copy | Draw fewer marks | No |
| `TooManyVertices` | 500,000 vertices in one contour of a stroke | Draw the line as several contours, which adds caps where they meet | Sometimes, if the contour has curves |
| `NestingTooDeep` | 256 levels of pictures | Nest fewer pictures inside each other | No |
| `CurveTooLarge` | 16 levels of subdivision | Look for a control point far outside the page | Yes, once the curve is small enough in pixels |
| `PenTooWide` | 65,536 edges in one rounded corner or cap | Use a narrower pen | Yes, once the pen is narrow enough in pixels |
| `TooManyDashBoundaries` | 1 million ends of dashes and gaps in one contour | Use longer dashes or a solid pen, or shorten a long pattern | Rarely |
| `DashesTooShort` | None | Use longer dashes and gaps or a solid pen | Rarely, for example on a curve |
| `DashPatternTooLong` | None | Use shorter dashes and gaps or a solid pen | No |
| `ClipNotInvertible` | None | Look for nested pictures made extremely small, large or flat | Sometimes, if they are made extremely large |

- **Long dash patterns.** `TooManyDashBoundaries` also counts the ends passed to find where the pattern starts. A pattern
  with very many entries can reach the limit there, however long its dashes are. To keep the same drawing, add or subtract
  the length of the whole pattern to bring `DashPhase` closer to zero. An odd pattern repeats after two passes, so use twice
  its length. If the entries repeat themselves, list them once.
- **Dashes and scale.** The lengths of dashes do not depend on the scale. The renderer measures a curve along the straight
  pieces that it draws, and those do depend on it, so a dashed curve can fail at one scale and not at another.
- **Retry.** The same picture fails again at the same scale. After a failure, dispose the stream and start with a new one,
  or set its length to zero if it can seek. A new scale gives an image of another size, so ask `GetPixelSize` again and
  allocate a new buffer for `RenderInto`.
- **SVG instead.** `SvgWriter` has none of these limits, so it suits a picture with too many marks, points or edges. A
  viewer can still be slow to open a very dense file.
- **Limits of SVG viewers.** Some viewers reject a file with very deep nesting, or lose marks that are scaled extremely
  or lie far from the page. For `NestingTooDeep`, `CurveTooLarge` and `ClipNotInvertible`, change the picture before you
  write it as SVG. The
  [README of Drawing](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing/README.md#use-the-svg-file)
  gives the numbers.
- **Partial output.** `TooManySteps` and `TooMuchScanlineWork` can stop a picture after some rows are written. The other
  reasons come up before the first row. Discard the output in every case, because a later version can check at another time.
- **Other failures.** An invalid argument, a canceled call, a calculation that overflows and a stream that fails throw
  other exceptions. The sections above and the documentation of each method name them.
- **Base type.** `RasterizationException` derives from `InvalidOperationException`, so a `catch` of that type still handles
  it. Code that compares the exact type, such as `error.GetType() == typeof(InvalidOperationException)` or xUnit's
  `Assert.Throws<InvalidOperationException>`, must name the new type.

## Scope and limits

Fills support both winding rules. Strokes support caps, joins, miter limits and dashes. Rectangular clips follow
the transforms of nested pictures. Repeated symbols and recorded glyph outlines retain their paint order.
Rendering needs no installed fonts. When recording text, load only trusted fonts. Gradients, isolated groups
and placing bitmaps inside pictures are outside this library.

In a browser, use SVG for interactive figures. Rendering a dense picture to pixels can block the UI thread.

Each positive scaled dimension rounds up once. Use a finite positive scale, at most 65,536 pixels on each axis
and at most 64 million pixels overall. Invalid dimensions fail before allocating the output.

Coverage uses 8 × 8 samples per pixel. Features smaller than the sample spacing can disappear. The renderer subdivides
curves until the estimated error is at most 0.01 pixel, with up to 16 levels of subdivision. A round cap or join can use
up to 65,536 segments per arc. A picture can have up to 256 levels of nesting, one million marks and two million
nonhorizontal edges. Each stroke contour can have up to 500,000 vertices and one million dash boundaries, including
those crossed to locate the initial phase.

A stroke of a path with 256 points or more does not need a list of edges. Each segment, join and cap of it counts as two
edges, however round it is. A solid line with 100,000 values therefore fits, however jagged it is.

An odd dash pattern repeats after two passes. Rendering throws `InvalidOperationException` if their combined length
exceeds the range of a `double`, or if a positive dash or gap is too short to advance along a segment. If a dashed
segment's length overflows before scaling, rendering throws `OverflowException`.

For each clip, the combined transform from the child picture to pixels must pass `Affine2D.TryInvert`. Even when
each step has an inverse, their product can be too large or small to invert, which throws `RasterizationException`.

The renderer limits preparation and band replay to 16 million steps. The scanline budget counts up to one billion
edges, clips, scanlines and pixels in total. Exceeding a geometry or work limit throws `RasterizationException`, and
[its reason](#handle-a-picture-that-cannot-be-rendered) says which one.

Run the [scatter benchmark](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/benchmarks/Scatter.cs)
from the repository root with `dotnet run --file drawing/benchmarks/Scatter.cs -c Release --`.
It checks all 960,000 pixels and reports recording, first render, repeated renders and PNG encoding separately.
The [measurements of dense lines](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/benchmarks/Dense-lines.md)
show how long a jagged line with up to 100,000 values takes.
