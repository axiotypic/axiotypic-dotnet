# Axiotypic.Drawing.Text

This library draws a line of text into a picture as the outlines of its glyphs. An SVG file of the picture then needs no
font, and does not depend on the fonts of the person who opens it. The project is in development and has packaging
disabled.

It joins two libraries that do not know each other. [Typography](../../../typography/src/Axiotypic.Typography/README.md)
sets the text, and [Drawing](../Axiotypic.Drawing/README.md) records the picture and writes it.

## Draw a line of text

The first pen position goes to the point that you give, and the glyphs stand on the line through it. `Advance` is the
width of the text, so subtract it to end a text at a position.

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

## Turn a text

Draw it into a picture of its own, and place that picture. This title reads upward and starts at (30, 200), so its page
is taller than the one above.

```csharp
var title = new PictureBuilder(new SizeD(0, 0));
title.DrawText(name, new PointD(0, 0), Colors.Black);

var chart = new PictureBuilder(new SizeD(300, 220));
chart.DrawPicture(title.Build(), Affine2D.RotationDegrees(-90).Then(Affine2D.Translation(30, 200)));

using var chartFile = File.Create("chart.svg");
SvgWriter.Write(chart.Build(), chartFile);
```

```fsharp
let title = PictureBuilder(SizeD(0., 0.))
title.DrawText(name, PointD(0., 0.), Colors.Black)

let chart = PictureBuilder(SizeD(300., 220.))
chart.DrawPicture(title.Build(), Affine2D.RotationDegrees(-90.).Then(Affine2D.Translation(30., 200.)))

let saveChart () =
    use file = System.IO.File.Create "chart.svg"
    SvgWriter.Write(chart.Build(), file)
```

## What to know

- **Ink.** `line.InkBounds` has a value unless the line paints nothing. `ToRectD` turns that value into a rectangle of the
  picture. Give it the same baseline as `DrawText`.
- **Shared glyphs.** A file defines each glyph once, whatever the number of its uses, sizes and calls. Two glyphs are the
  same if they come from the same `FontFace` object, so load each font once.
- **Fonts.** You can close the stream of a font as soon as it is loaded. A picture does not keep the font in memory.
- **The original text.** The picture holds it beside the outlines. In an SVG file it is the title of the label, and the
  description of the file lists each different text once. A viewer cannot find or select the text as text.
- **Characters that XML does not allow.** The file has U+FFFD in place of a control character or half of a surrogate pair.
  Such a character is in a line only if the style replaces unsupported text.
- **Text with no ink.** A line of spaces records nothing, not even its text.
- **Hidden text.** If a clip hides a text, the file still has it, unless the clip lies outside the ink bounds of the
  picture that it cuts.
