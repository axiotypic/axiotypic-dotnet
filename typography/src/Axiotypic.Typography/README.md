# Axiotypic.Typography

This library reads a font that you supply and gives the shape of each glyph, with no native library or installed font.
The project is in development and has packaging disabled. It cannot lay out text yet. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes that add it, in order.

## Read a font

Load the font once and keep it. Any number of threads can use it at the same time.

```csharp
using Axiotypic.Typography;

using var stream = File.OpenRead("NotoSans-Regular.ttf");
var face = FontFace.Load(stream); // It copies the font, so you can close the stream.

// Print the outline of glyph 36, an A, at a size of 12.
var scale = 12.0 / face.UnitsPerEm;
foreach (var segment in face.GetOutline(36).Segments)
{
    Console.WriteLine($"{segment.Kind} {segment.X * scale} {segment.Y * scale}");
}
```

```fsharp
open Axiotypic.Typography
open System.IO

let face =
    use stream = File.OpenRead "NotoSans-Regular.ttf"
    FontFace.Load stream // It copies the font, so you can close the stream.

// Print the outline of glyph 36, an A, at a size of 12.
let scale = 12. / float face.UnitsPerEm

for segment in face.GetOutline(36).Segments do
    printfn $"{segment.Kind} {segment.X * scale} {segment.Y * scale}"
```

A glyph ID is the position of a glyph in one font. An outline is in font units, with y pointing up. Fill it with the
nonzero rule.

## Which fonts it reads

The library reads static TrueType fonts, usually `.ttf` files, with a Unicode character map in format 4 or 12. It
refuses collections, web fonts (WOFF and WOFF2), variable fonts, color fonts and fonts with CFF outlines.

`FontFace.Load` throws a `TypographyException` for a font that it cannot read. Each entry of `Diagnostics` has a code to
test and a message that names the format or the table. `Load` checks the tables, and `GetOutline` checks the glyph. A
font with one damaged glyph therefore loads, and only that glyph fails.

| Limit | Value |
| --- | --- |
| File size | 32 MiB |
| Tables in a font | 64 |
| Points in a glyph | 20,000 |
| Components in a glyph | 256 |
| Components inside components | 8 levels |

Load only fonts that you trust. The checks and limits stop many damaged files, but nobody has tested them against a
file made to cause harm.

## Scope

See the [typography design](../../../docs/typography.md) for the proposed API and its scope.

Typography references no other Axiotypic library. An application can measure text without Drawing or Plot.
