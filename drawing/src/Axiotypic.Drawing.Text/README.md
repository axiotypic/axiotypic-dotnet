# Axiotypic.Drawing.Text

This library draws a line of text as glyph outlines. Anyone can view the SVG file without installing the font. The
bridge takes a finished single line. It does not wrap paragraphs, find fonts or emit selectable SVG text.

[Typography](https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography/README.md)
places each glyph on the line.
[Drawing](https://github.com/axiotypic/axiotypic-dotnet/blob/main/drawing/src/Axiotypic.Drawing/README.md) records the
picture and writes the SVG.

## Draw and align a line of text

These examples use the separate `Axiotypic.Typography.Fonts.DejaVuSans` package for the font.

With four arguments, `DrawText` puts the start of the baseline at the given point. Pass a `TextAlignment` to align the
line's `Advance` to the anchor instead: `Left` starts at the anchor, `Center` puts the midpoint of the advance on it,
and `Right` puts the final pen position there. Alignment uses `Advance`, so it includes trailing spaces.

```csharp
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

var style = new TextStyle(DejaVuSans.Regular, size: 16);
var name = TextLayout.SingleLine("Température", style);
var note = TextLayout.SingleLine("Mean", style);
var value = TextLayout.SingleLine("−12.5 °C", style);

var page = new PictureBuilder(new SizeD(300, 44));
page.DrawText(name, new PointD(12, 26), Colors.Black, TextAlignment.Left);
page.DrawText(note, new PointD(150, 26), Colors.Gray, TextAlignment.Center);
page.DrawText(value, new PointD(288, 26), Colors.Black, TextAlignment.Right);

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
let note = TextLayout.SingleLine("Mean", style)
let value = TextLayout.SingleLine("−12.5 °C", style)

let page = PictureBuilder(SizeD(300., 44.))
page.DrawText(name, PointD(12., 26.), Colors.Black, TextAlignment.Left)
page.DrawText(note, PointD(150., 26.), Colors.Gray, TextAlignment.Center)
page.DrawText(value, PointD(288., 26.), Colors.Black, TextAlignment.Right)

let save () =
    use file = System.IO.File.Create "label.svg"
    SvgWriter.Write(page.Build(), file)
```

## Center visible ink

Bearings, italic overhangs, descenders and surrounding spaces can move a line's visible marks away from the center of
its advance. Call `GetCenteredInkBaseline` to find the baseline start that centers `InkBounds` on a target point. It
returns `null` (`None` in F# through `Option.ofNullable`) for a line with no ink, such as an empty or whitespace-only
line.

```csharp
var box = new RectD(20, 10, 80, 36);
var badge = TextLayout.SingleLine("ƒ", style);
if (badge.GetCenteredInkBaseline(box.Center) is { } baseline)
{
    page.DrawRectangle(box, new Pen(Colors.Gray, 1));
    page.DrawText(badge, baseline, Colors.Black);
}
```

```fsharp
let box = RectD(20., 10., 80., 36.)
let badge = TextLayout.SingleLine("ƒ", style)

match Option.ofNullable (badge.GetCenteredInkBaseline box.Center) with
| Some baseline ->
    page.DrawRectangle(box, Pen(Colors.Gray, 1.))
    page.DrawText(badge, baseline, Colors.Black)
| None -> ()
```

## Rotate a label

Pass `rotationDegrees` to turn a line about its baseline anchor after alignment. A positive angle turns clockwise on the
page, matching `Affine2D`, so `-90` makes a label read upward. The first title starts at (30, 200) and reads upward. The
second is centered on (270, 110) and reads upward. To scale a label or clip it, draw it into a picture of its own and
place that with `DrawPicture`.

```csharp
var chart = new PictureBuilder(new SizeD(300, 220));
chart.DrawText(name, new PointD(30, 200), Colors.Black, rotationDegrees: -90);
chart.DrawText(name, new PointD(270, 110), Colors.Black, TextAlignment.Center, -90);

using var chartFile = File.Create("chart.svg");
SvgWriter.Write(chart.Build(), chartFile);
```

```fsharp
let chart = PictureBuilder(SizeD(300., 220.))
chart.DrawText(name, PointD(30., 200.), Colors.Black, rotationDegrees = -90.)
chart.DrawText(name, PointD(270., 110.), Colors.Black, TextAlignment.Center, -90.)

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
  once per `FontFace` object and glyph ID, even across sizes, alignments and turns. Reuse the face to share outlines. A
  picture does not keep the font in memory.
- **Original text.** The outlines cannot be selected as text. Each recorded label has its own SVG title, including
  spaces, hidden characters and text shown as replacement glyphs. The writer replaces characters that XML forbids, such
  as an unpaired surrogate, with U+FFFD. The file description lists each distinct resulting label once, in paint order.
- **Hidden text.** Clipping a picture can leave hidden labels in the SVG, including their titles and descriptions.
  Remove sensitive text before drawing.
