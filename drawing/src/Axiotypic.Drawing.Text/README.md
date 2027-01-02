# Axiotypic.Drawing.Text

This library draws a line of text as glyph outlines. Anyone can view the SVG file without installing the font.
The bridge takes a finished single line. It does not wrap paragraphs, find fonts or emit selectable SVG text.

[Typography](https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography/README.md)
places each glyph on the line.
[Drawing](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing/README.md)
records the picture and writes the SVG.

## Draw a line of text

These examples use the separate `Axiotypic.Typography.Fonts.DejaVuSans` package for the font.

Give `DrawText` the starting point on the baseline. Subtract `Advance` from the right margin to put the final pen
position there. This distance includes trailing spaces. For the visible edges, use `InkBounds`. To reserve room for the
whole label, use `LayoutBounds`.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

var style = new TextStyle(DejaVuSans.Regular, size: 16);
var name = TextLayout.SingleLine("Température", style);
var value = TextLayout.SingleLine("−12.5 °C", style);

var page = new PictureBuilder(new SizeD(300, 44));
page.DrawText(name, new PointD(12, 26), Colors.Black);
page.DrawText(value, new PointD(288 - value.Advance, 26), Colors.Black);

using var file = File.Create("label.svg");
SvgWriter.Write(page.Build(), file);
```

```fsharp
open Axiotypic.Drawing
open Axiotypic.Drawing.Text
open Axiotypic.Typography
open Axiotypic.Typography.Fonts

let style = TextStyle(DejaVuSans.Regular, size = 16.)
let name = TextLayout.SingleLine("Température", style)
let value = TextLayout.SingleLine("−12.5 °C", style)

let page = PictureBuilder(SizeD(300., 44.))
page.DrawText(name, PointD(12., 26.), Colors.Black)
page.DrawText(value, PointD(288. - value.Advance, 26.), Colors.Black)

let save () =
    use file = System.IO.File.Create "label.svg"
    SvgWriter.Write(page.Build(), file)
```

## Rotate a label

Draw the label in its own picture, then place it on the chart. The title starts at (30, 200) and reads upward.
A nested picture can have a page of size zero because its page does not clip the drawing.

```csharp
var title = new PictureBuilder(new SizeD(0, 0));
title.DrawText(name, new PointD(0, 0), Colors.Black);

var chart = new PictureBuilder(new SizeD(300, 220));
chart.DrawPicture(title.Build(), Affine2D.CreateRotationDegrees(-90).Then(Affine2D.CreateTranslation(30, 200)));

using var chartFile = File.Create("chart.svg");
SvgWriter.Write(chart.Build(), chartFile);
```

```fsharp
let title = PictureBuilder(SizeD(0., 0.))
title.DrawText(name, PointD(0., 0.), Colors.Black)

let chart = PictureBuilder(SizeD(300., 220.))
chart.DrawPicture(title.Build(), Affine2D.CreateRotationDegrees(-90.).Then(Affine2D.CreateTranslation(30., 200.)))

let saveChart () =
    use file = System.IO.File.Create "chart.svg"
    SvgWriter.Write(chart.Build(), file)
```

## What to know

- **Ink.** If `line.InkBounds` has a value, call `ToRectD` on that value with the same baseline as `DrawText`. It rounds
  the edges outward to cover the ink. A transparent line or a line with no ink records nothing.
- **Scale.** Each run uses its own font's units per em. If the ratio of size to units per em is too small or too large
  for `Affine2D.TryInvert`, `DrawText` throws `ArgumentException` even for an invisible line.
- **Fonts.** Load only fonts you trust. You can close the stream once you load a font. Each SVG file defines a glyph
  once per `FontFace` object and glyph ID, even at several sizes. Reuse the face to share outlines. A picture does
  not keep the font in memory.
- **Original text.** The outlines cannot be selected as text. Each recorded label has its own SVG title, including spaces,
  hidden characters and text shown as replacement glyphs. The writer replaces characters that XML forbids, such as an
  unpaired surrogate, with U+FFFD. The file description lists each distinct resulting label once, in paint order.
- **Hidden text.** Clipping a picture can leave hidden labels in the SVG, including their titles and descriptions.
  Remove sensitive text before drawing.
