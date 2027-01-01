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

An odd dash pattern repeats after two passes. Rendering throws `InvalidOperationException` if their combined length
exceeds the range of a `double`, or if a positive dash or gap is too short to advance along a segment. If a dashed
segment's length overflows before scaling, rendering throws `OverflowException`.

For each clip, the combined transform from the child picture to pixels must pass `Affine2D.TryInvert`. Even when
each step has an inverse, their product can be too large or small to invert. Rendering then throws
`InvalidOperationException`.

The renderer limits preparation and band replay to 16 million steps. The scanline budget counts up to one billion
edges, clips, scanlines and pixels in total. Exceeding a geometry or replay limit throws `InvalidOperationException`.

Run the [scatter benchmark](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/benchmarks/Scatter.cs)
from the repository root with `dotnet run --file drawing/benchmarks/Scatter.cs -c Release --`.
It checks all 960,000 pixels and reports recording, first render, repeated renders and PNG encoding separately.
