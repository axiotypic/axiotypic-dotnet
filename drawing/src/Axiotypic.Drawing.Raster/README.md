# Axiotypic.Drawing.Raster

Render an [Axiotypic.Drawing](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing/README.md)
picture to pixels using .NET. The project has packaging disabled. SVG works without this library.

## Render a picture

Use the same picture for several sizes. The scale is pixels per logical unit. The scale defaults to 1.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;

var builder = new PictureBuilder(new SizeD(80, 40));
builder.FillRectangle(new RectD(10, 5, 60, 30), Colors.SteelBlue);
var picture = builder.Build();

using var bitmap = Rasterizer.Render(picture, background: Colors.White);
ReadOnlySpan<byte> top = bitmap.GetRowSpan(0);
int stride = bitmap.Width * 4;
var buffer = new byte[stride * bitmap.Height];
bitmap.CopyPixelsTo(buffer, stride);
Rasterizer.RenderInto(picture, buffer, stride);
```

```fsharp
open System
open Axiotypic.Drawing
open Axiotypic.Drawing.Raster

let builder = PictureBuilder(SizeD(80., 40.))
builder.FillRectangle(RectD(10., 5., 60., 30.), Colors.SteelBlue)
let picture = builder.Build()

let render () =
    use bitmap = Rasterizer.Render(picture, background = Colors.White)
    let stride = bitmap.Width * 4
    let buffer = Array.zeroCreate<byte> (stride * bitmap.Height)
    bitmap.CopyPixelsTo(buffer.AsSpan(), stride)
    Rasterizer.RenderInto(picture, buffer.AsSpan(), stride)
    buffer
```

## Read the pixels

Each row contains red, green, blue and alpha bytes in that order, from left to right. Row zero is at the top.
A transparent pixel is all zeros. Colors are straight sRGB. Rendering blends premultiplied colors in encoded sRGB
and rounds only after applying the background, which defaults to transparent.

- `Render` owns the buffer. Dispose the bitmap after the last use of its read-only row spans.
- `RenderInto` replaces pixels in your buffer. To preserve a row after disposal, copy it or use `CopyPixelsTo`.
  Both calls leave padding alone. With stride in bytes, allow at least `4 * width` per row and
  `(height - 1) * stride + 4 * width` overall. The last row needs no padding.
- Cancellation throws `OperationCanceledException`. Discard partial rows after any failure.

## Scope and limits

Fills support both winding rules. Strokes support caps, joins, miter limits and dashes. Rectangular clips follow
the transforms of nested pictures. Repeated symbols and recorded glyph outlines retain their paint order.
Rendering needs no installed fonts. When recording text, load only trusted fonts. Gradients, isolated groups
and placing bitmaps inside pictures are outside this library.

Each positive scaled dimension rounds up once. Use a finite positive scale, at most 65,536 pixels on each axis
and at most 64 million pixels overall. Invalid dimensions fail before allocating the output.

Coverage uses 8 × 8 samples per pixel. Features smaller than the sample spacing can disappear. The renderer
subdivides curves to within 0.01 pixel, with a limit of 16 subdivisions along any branch. It throws
`InvalidOperationException` when geometry or replay exceeds its limits. These include 256 levels of nesting,
one million marks, two million nonhorizontal edges, 500,000 vertices and one million dash boundaries per
stroke contour. The renderer also limits total preparation and band replay to 16 million steps and scanline
work to one billion operations. These are upper bounds, so a picture can hit one limit before another.
