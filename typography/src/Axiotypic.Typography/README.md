# Axiotypic.Typography

This library measures a line of text and places its glyphs, in fonts that you supply. It needs no native library or
installed font. The project is in development and has packaging disabled. The
[implementation plan](../../../docs/plotting-implementation-plan.md) lists the changes still to come, in order.

## Lay out a line

Choose a font and a size once, and use the style for any number of lines. This prints the width of a label and the place
of each glyph.

```csharp
using Axiotypic.Typography;

using var stream = File.OpenRead("NotoSans-Regular.ttf");
var style = new TextStyle(FontFace.Load(stream), size: 16);
var line = TextLayout.SingleLine("AV office", style);

Console.WriteLine($"{line.Advance:F3} wide"); // 64.864 wide
foreach (var run in line.Runs)
{
    foreach (var (glyph, range) in run.Glyphs.Zip(run.TextRanges))
    {
        Console.WriteLine($"Glyph {glyph.GlyphId} at {glyph.OriginX:F3} shows '{line.Text.Substring(range.Start, range.Length)}'");
    }
}
```

```fsharp
open Axiotypic.Typography
open System.IO

let style =
    use stream = File.OpenRead "NotoSans-Regular.ttf"
    TextStyle(FontFace.Load stream, size = 16.)

let line = TextLayout.SingleLine("AV office", style)

printfn $"%.3f{line.Advance} wide" // 64.864 wide

for run in line.Runs do
    for glyph, range in Seq.zip run.Glyphs run.TextRanges do
        printfn $"Glyph {glyph.GlyphId} at %.3f{glyph.OriginX} shows '{line.Text.Substring(range.Start, range.Length)}'"
```

The font joins the letters `ffi` into one glyph, and its range has all three. Lengths have the unit of the size. They
count from the start of the baseline, with y pointing down.

- **`Advance`** is the distance to the next pen position, with any spaces at the end.
- **`Ascent` and `Descent`** are the space that the font asks for above and below the baseline, whatever its letters.
- **`InkBounds`** has the edges of what the line paints. It has no value for an empty text or one of spaces.

### Use more than one font

A font seldom has every character of a label. Noto Sans, for example, has no minus sign. Give the style more fonts, and
layout tries them in order for the text that the first one lacks.

```csharp
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

using var stream = File.OpenRead("NotoSans-Regular.ttf");
var style = new TextStyle(FontFace.Load(stream), size: 16) { FallbackFaces = [DejaVuSans.Regular] };
var line = TextLayout.SingleLine("−12.5 °C", style);

Console.WriteLine(line.Runs.Length); // 2, because the minus sign is in DejaVu Sans
```

```fsharp
open Axiotypic.Typography
open Axiotypic.Typography.Fonts
open System.Collections.Immutable
open System.IO

let style =
    use stream = File.OpenRead "NotoSans-Regular.ttf"
    TextStyle(FontFace.Load stream, size = 16., FallbackFaces = ImmutableArray.Create DejaVuSans.Regular)

let line = TextLayout.SingleLine("−12.5 °C", style)

printfn $"{line.Runs.Length}" // 2, because the minus sign is in DejaVu Sans
```

- **Drawing.** A glyph ID means something only in the font of its run, so take the outline from `run.Face`.
- **Letters and marks.** A letter, its marks and its variation selector come from one font. If an invisible character,
  such as a non-joiner, stands before a mark, that holds only if one font has them all.
- **Height.** `Ascent` and `Descent` are the largest of the fonts that the line uses, with the first one always included.
  Lines in one style can thus have different heights. For rows of one height, use the largest values of all the lines.
- **Features.** The first font must have each feature that the style turns on. In another font, a feature that it lacks
  has no effect. With `tnum`, digits have equal widths, and a minus sign from a second font keeps its own width.
- **No other fonts.** The library never looks for installed fonts. A style takes up to 32 fallback fonts.

### Text that it cannot set

`SingleLine` throws a `TypographyException`, and `TrySingleLine` returns `false`. Both give a list of diagnostics, each
with a code and a range of the text. The library never leaves out a character that it cannot set.

A rule in the font can remove a glyph, for example to join two letters. The line then has no diagnostic if another glyph
nearby is left, and the range of that glyph takes in the removed text.

| Text | Result |
| --- | --- |
| Latin, Greek and Cyrillic, with digits and symbols | A line, if the fonts have the characters |
| Other scripts, and any text from right to left | `UnsupportedScript`, with the fonts tried, and the script if there is one |
| A letter with a mark that only other scripts use, such as a Hebrew point | `UnsupportedScript`, with the script if it is known |
| Private-use characters, even if a font has them | `UnsupportedScript`, with the script `Zzzz`, which means unknown |
| A character that every font lacks, or a control character such as a tab | `MissingGlyph`, with the fonts tried |
| An invisible character, such as a joiner, a zero-width space or a soft hyphen | A line, with no ink or width for it |
| A variation selector that asks for a form that no font has, such as an emoji | `UnsupportedPresentation` |
| Half of a surrogate pair | `InvalidText` |
| A line break | `LineBreak` |
| A size so large or small that a `double` cannot hold the positions | `LimitExceeded` |

To show the box of the first font in place of such text, set `UnsupportedText` to `UnsupportedText.Replace`. The line
then lists each range that it replaced in `Diagnostics`. For `UnsupportedPresentation` it shows the ordinary form of the
character and no box. These still stop it: a line break, a size that is too large or too small, a language or a feature
that is not supported, a damaged font, a layout rule of a kind that the library lacks, and a limit on the work.

An invisible character has the glyph of a space with no advance, so its range stays in the line. If the font has no
empty space, the character joins the range of the glyph beside it. A line of only such characters can then give
`MissingGlyph`. Letters kern across an invisible character.
A zero-width joiner lets the letters around it join, a non-joiner keeps them apart, and the font can have rules for both.

A variation selector asks for a form of the character before it. A font can have a glyph for the two together. The
library looks for it in the character map, where OpenType puts such pairs, and not in the layout rules. If no
font has one, only some selectors are a problem:

- **Text, U+FE0E.** Never a problem. The library draws plain outlines, which is the form that it asks for.
- **Emoji, U+FE0F.** A problem after a character that can be an emoji, such as a heart or a digit. Anywhere else it means
  nothing, and the line shows nothing for it.
- **Any other.** A problem after an ordinary character. An example is U+FE00 after a zero, for a zero with a stroke.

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

The library sets one horizontal line in one font. It does not break lines into paragraphs or look for another font. See
the [typography design](../../../docs/typography.md) for what comes later.

Typography references no other Axiotypic library. An application can measure text without Drawing or Plot.
