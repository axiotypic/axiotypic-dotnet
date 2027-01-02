# Axiotypic.Typography

This library measures a line of text and places its glyphs, in a font that you supply. It needs no native library or
installed font. Load only trusted fonts. See the [qualification table](#scope) for the scripts and formats covered.

## Lay out a line

Choose a font and a size once, and use the style for any number of lines. This prints the advance of a label and where to
draw each glyph.

```csharp
using Axiotypic.Typography;

using var stream = File.OpenRead("NotoSans-Regular.ttf");
var style = new TextStyle(FontFace.Load(stream), size: 16);
var line = TextLayout.SingleLine("AV office", style);

Console.WriteLine($"{line.Advance:F3} to the next pen position"); // 64.864
foreach (var run in line.Runs)
{
    foreach (var (glyph, range) in run.Glyphs.Zip(run.TextRanges))
    {
        Console.WriteLine($"Glyph {glyph.GlyphId} at ({glyph.DrawX:F3}, {glyph.DrawY:F3}) shows '{line.Text.Substring(range.Start, range.Length)}'");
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

printfn $"%.3f{line.Advance} to the next pen position" // 64.864

for run in line.Runs do
    for glyph, range in Seq.zip run.Glyphs run.TextRanges do
        printfn $"Glyph {glyph.GlyphId} at (%.3f{glyph.DrawX}, %.3f{glyph.DrawY}) shows '{line.Text.Substring(range.Start, range.Length)}'"
```

The font joins the letters `ffi` into one glyph, and its range has all three. Lengths have the unit of the size. They
count from the start of the baseline, with y pointing down.

### Choose a measure

| To | Use |
| --- | --- |
| Continue the line, or align the ends of lines by pen position | `Advance`, the distance to the next pen position. It includes spaces at the end. |
| Give several lines the same baseline and height | `Ascent` and `Descent`, the largest distances above and below the baseline that the primary face and the fallbacks used on the line ask for |
| Align or surround what the reader sees | `InkBounds`, the edges of what the line paints. It has no value for an empty text or one of spaces. |
| Reserve space, so that nothing is cut off and spaces still count | `LayoutBounds`, the edges around all of the above. It always has a value. |

Neither the advance nor the ink is enough to fit a label. These lengths are for Noto Sans at a size of 1,000. The `j`
starts 55 to the left of the first pen position, and the `f` ends 43 to the right of the last one.

| Text | `Advance` | `InkBounds` width | `LayoutBounds` width |
| --- | ---: | ---: | ---: |
| `jgf` | 1,217 | 1,315 | 1,315 |
| `jgf` and three spaces | 1,997 | 1,315 | 2,052 |
| Three spaces | 780 | No ink | 780 |

`LayoutBounds` counts from the start of the baseline, so its left edge is negative where ink starts before it. Subtract
`Left` and `Top` to find the baseline of a label whose box has its corner at (20, 10).

```csharp
var label = TextLayout.SingleLine("jgf", style);
var box = label.LayoutBounds;
Console.WriteLine($"Reserve {box.Width:F3} by {box.Height:F3}");
Console.WriteLine($"Start the baseline at ({20 - box.Left:F3}, {10 - box.Top:F3})");
```

```fsharp
let label = TextLayout.SingleLine("jgf", style)
let box = label.LayoutBounds
printfn $"Reserve %.3f{box.Width} by %.3f{box.Height}"
printfn $"Start the baseline at (%.3f{20. - box.Left}, %.3f{10. - box.Top})"
```

A font rule can move the pen back past the start of the line. `Advance` is then negative, and `LayoutBounds` reaches from
there to the start or beyond. `Width` and `Height` subtract the edges of a `TextBounds` as they are. They are negative if
you make one with its edges in the wrong order, and infinite if a `double` cannot hold the distance.

### Find where to draw a glyph

Each glyph has a pen position, `OriginX` and `OriginY`, and an offset from it. `DrawX` and `DrawY` are their sums. Use
them to draw the outline, and do not add the offset again. Use the origin and `Advance` to follow the pen.

The two places differ for a mark that the font moves over its letter. This text is an `l` and a combining circumflex. In
Noto Sans at a size of 1,000, the pen is at (258, 0) for the circumflex, and the glyph goes at (127, −224).

```csharp
var accented = TextLayout.SingleLine("l\u0302", style.WithSize(1000));
foreach (var glyph in accented.Runs[0].Glyphs)
{
    Console.WriteLine($"Pen at ({glyph.OriginX}, {glyph.OriginY}), draw at ({glyph.DrawX}, {glyph.DrawY})");
}
```

```fsharp
let accented = TextLayout.SingleLine("l\u0302", style.WithSize 1000.)

for glyph in accented.Runs[0].Glyphs do
    printfn $"Pen at ({glyph.OriginX}, {glyph.OriginY}), draw at ({glyph.DrawX}, {glyph.DrawY})"
```

Skip a glyph with `IsHidden` set. It keeps a place for its text and paints nothing.

### Use the same style at another size

`WithSize` makes a style with the same font, fallbacks, features, language and choice for unsupported text. This sets a
smaller caption in the style of the label above. The original style does not change.

```csharp
var caption = style.WithSize(style.Size * 0.85);
var captionLine = TextLayout.SingleLine("AV office", caption);
```

```fsharp
let caption = style.WithSize(style.Size * 0.85)
let captionLine = TextLayout.SingleLine("AV office", caption)
```

### Text that it cannot set

`SingleLine` throws a `TypographyException`, and `TrySingleLine` returns `false`. Both give a list of diagnostics, each
with a code and a range of the text. The library never leaves out a character that it cannot set.

A font rule can remove a glyph, for example to join two letters. A neighboring glyph can then take in the removed text.
If only hidden slots remain for a letter, layout reports `MissingGlyph`.

| Text | Result |
| --- | --- |
| Latin, Greek and Cyrillic, with digits and symbols | A line, if the font has the characters |
| Other scripts, and any text from right to left | `UnsupportedScript`, with the fonts tried, and the script if there is one |
| A letter with a mark that only other scripts use, such as a Hebrew point | `UnsupportedScript`, with the script if it is known |
| Private-use characters, even if the font has them | `UnsupportedScript`, with the script `Zzzz`, which means unknown |
| A character that the font lacks, or a control character such as a tab | `MissingGlyph`, with the fonts tried |
| Zero-width joiner, non-joiner, zero-width space and soft hyphen | Hidden on an unbroken line, with source ranges preserved |
| A variation selector with a supported base | Uses the selected glyph or keeps the base and reports `UnsupportedPresentation` |
| Half of a surrogate pair | `InvalidText` |
| A line break | `LineBreak` |
| A size so large or small that a `double` cannot hold the positions | `LimitExceeded` |

To show the font's box in place of such text, set `UnsupportedText` to `UnsupportedText.Replace`. The line then lists
each range that it replaced in `Diagnostics`. A line break, an unusable size, an unsupported language, feature or
layout rule, a damaged font or a work limit still stops layout.

Set `TextStyle.FallbackFaces` to an ordered list of additional faces. Layout tries a whole cluster at a time. For
example, a second face can supply the minus sign in `−12.5 °C`. A supported base and selector pair in a format 14
character map wins over a face with just the base. Layout checks the original pair before normalizing the base. It
chooses a face before shaping. If a subsequent font rule produces a missing glyph, layout reports it without trying more
faces. A renderer must skip slots with `IsHidden` set. Pass a cancellation token to `TextLayout.SingleLine` or
`TextLayout.TrySingleLine` to cancel before layout or between clusters. Both then throw an `OperationCanceledException`.

### Language and font features

Set `TextStyle.Language` to a BCP 47 language tag. Only its first part selects the language, so `sr` and `sr-Cyrl-RS`
both request Serbian forms. See the [language table](https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography/Internal/Planning/OpenTypeTags.cs)
for the recognized tags. A font without forms for that language uses its default forms.

Use `TextStyle.Features` to turn a feature on or off. This style asks for digits of equal width and turns off standard
ligatures.

```csharp
using Axiotypic.Typography;

using var stream = File.OpenRead("NotoSans-Regular.ttf");
var style = new TextStyle(FontFace.Load(stream), size: 16)
{
    Features = [FontFeature.TabularFigures, FontFeature.StandardLigatures(false)],
};
```

```fsharp
open Axiotypic.Typography
open System.Collections.Immutable
open System.IO

let style =
    use stream = File.OpenRead "NotoSans-Regular.ttf"

    TextStyle(
        FontFace.Load stream,
        size = 16.,
        Features = ImmutableArray.Create(FontFeature.TabularFigures, FontFeature.StandardLigatures false)
    )
```

Each name stands for an OpenType tag and a value.

| Name | Same as | Without it |
| --- | --- | --- |
| `TabularFigures` | `FontFeature("tnum")` | The font's usual digits |
| `ProportionalFigures` | `FontFeature("pnum")` | The font's usual digits |
| `LiningFigures` | `FontFeature("lnum")` | The font's usual digits |
| `OldStyleFigures` | `FontFeature("onum")` | The font's usual digits |
| `SlashedZero` | `FontFeature("zero")` | The font's usual zero |
| `SmallCapitals` | `FontFeature("smcp")` | Ordinary small letters |
| `Kerning(true)` or `Kerning(false)` | `FontFeature("kern", 1)` or `FontFeature("kern", 0)` | On where the font has it |
| `StandardLigatures(true)` or `StandardLigatures(false)` | `FontFeature("liga", 1)` or `FontFeature("liga", 0)` | On where the font has them |

Use the constructor for the other [supported tags](https://github.com/axiotypic/axiotypic-dotnet/blob/main/typography/src/Axiotypic.Typography/FontFeature.cs).
A style refuses contradictory choices, such as `TabularFigures` with `ProportionalFigures`, with an `ArgumentException`.

A feature that you turn on is a requirement. Layout reports `UnsupportedFeature` if a face that it uses, including a
fallback, lacks the feature for the script of the text and the language of the style. To use kerning or ligatures only
where the font has them, leave them out of `Features`.

A feature that you turn off needs nothing from the font. Rules that the font requires, or that another active feature
uses, still apply.

The names are in this package, but the glyphs come from your font. `Axiotypic.Typography.Fonts.DejaVuSans` has kerning
for every supported script. It has standard ligatures for Latin only, and not when the language is Catalan, Galician or
Spanish. `Axiotypic.Typography.Fonts.NotoSansMath` has kerning and no standard ligatures. Neither has the other features
in the table, so layout reports `TabularFigures` as unsupported. The ordinary digits 0 to 9 already have equal widths in
both.

## Read a font

Load the font once and keep it. Any number of threads can use it at the same time.

```csharp
using System.Text;
using Axiotypic.Typography;

using var stream = File.OpenRead("NotoSans-Regular.ttf");
var face = FontFace.Load(stream); // It copies the font, so you can close the stream.

// Print the outline of an A at a size of 12.
if (face.TryGetGlyphId(new Rune('A'), out var glyphId))
{
    var scale = 12.0 / face.UnitsPerEm;
    foreach (var segment in face.GetOutline(glyphId).Segments)
    {
        Console.WriteLine($"{segment.Kind} {segment.X * scale} {segment.Y * scale}");
    }
}
```

```fsharp
open Axiotypic.Typography
open System.IO
open System.Text

let face =
    use stream = File.OpenRead "NotoSans-Regular.ttf"
    FontFace.Load stream // It copies the font, so you can close the stream.

// Print the outline of an A at a size of 12.
match face.TryGetGlyphId(Rune 'A') with
| true, glyphId ->
    let scale = 12. / float face.UnitsPerEm

    for segment in face.GetOutline(glyphId).Segments do
        printfn $"{segment.Kind} {segment.X * scale} {segment.Y * scale}"
| _ -> printfn "The font has no A."
```

A glyph ID is the position of a glyph in one font, from zero to `GlyphCount - 1`. `GetOutline` throws an
`ArgumentOutOfRangeException` for any other number. An outline is in font units, with y pointing up. Fill it with the
nonzero rule.

`TryGetGlyphId` looks up one Unicode scalar value in the character map of one face. It takes a `Rune`, so a symbol above
U+FFFF, such as `𝒩`, works like a letter. If the map has no glyph for the character, it returns `false` and sets the
ID to zero. Glyph zero is a real glyph, the one that the font shows for a missing character.

Use it to inspect a font, not to set text. It does not shape text, form ligatures, apply variation sequences, check that
layout supports the script or try a fallback face. `TextLayout` does those. To draw a line, use the glyph IDs and the
`Face` of each run.

## Which fonts it reads

The library reads static TrueType fonts, usually `.ttf` files, with a Unicode character map in format 4 or 12. It
refuses collections, web fonts (WOFF and WOFF2), variable fonts, color fonts and fonts with CFF outlines.

`FontFace.Load` throws a `TypographyException` for a font that it cannot read. Each entry of `Diagnostics` has a code to
test and a message describing the problem. `Load` checks the directory, metrics and main character map.
Layout reads the shaping tables on first use. Individual variation mappings, lookup rules and glyph outlines
are checked as needed, so a damaged font can load and then fail during layout or `GetOutline`.

`Load` throws an `ArgumentException` for a stream whose `CanRead` is false, such as a closed or write-only one. An error
from reading the stream, such as an `IOException`, reaches you unchanged.

When a composite aligns components by point number, an outline or phantom point of the new component must meet
an outline point of an earlier component.

| Limit | Value |
| --- | --- |
| File size | 32 MiB |
| Tables in a font | 64 |
| Points in a glyph | 20,000 |
| Components in a glyph | 256 |
| Components inside components | 8 levels |
| Fallback attempts | 8 per cluster |
| Cached ink measurements | Up to 8,192 per face. Collisions replace earlier entries. |
| Layout table records | 1,048,576 per GDEF, GSUB or GPOS parse. Repeated references count each time. |
| Lookup indices in selected features | 1,048,576 per table per plan |
| Glyph advances and offsets | Signed 32-bit font units before scaling |
| Multiple substitution | Up to 32 output glyphs for one input glyph |
| Ligatures and contextual input | Up to 16 components per ligature and 64 glyphs per matched input sequence |
| Nested lookups | Depth 6 and up to 1,024 calls per UTF-16 unit, with a minimum budget of 16,384 |
| Additional glyphs and comparisons | 64 and 16,384 per UTF-16 unit respectively, each with a minimum budget of 16,384 |
| Lookup work | 65,536 visits, nested calls, comparisons or slots copied or merged per UTF-16 unit, with a minimum budget of 1,048,576 |

Visits count glyphs, subtables, rules and actions. The per-unit limits apply to the entire line, including fallback
runs. Each budget is capped at 2,147,483,647.
Load only trusted fonts. The checks catch many damaged files but cannot guarantee safe handling of arbitrary fonts.

## Scope

The library sets one horizontal line using only fonts the caller supplies. It does not break paragraphs.
It uses Unicode 18 from Meziantou.Framework.Unicode 2.0.21 and a fork of SharpAstro.Fonts.Shaping 3.2.1951
based on revision `65775137a7d716babd806a7e3e2272225644741b`.

| Capability | Qualification |
| --- | --- |
| Latin, Greek, digits, scientific symbols, kerning and ligatures | Supported with a suitable font |
| Decomposed accents and stacked marks | Supported with a suitable font |
| Tabular and old-style digits, named language systems and Cyrillic | Supported for the documented features and languages |
| Invisible controls, selectors and explicit fallback | Supported, including supplementary characters |
| Arabic, Hebrew, right-to-left text and mixed directions | Declined |
| Indic and other scripts requiring reordering or a syllable model | Declined |
| Collections, variable, color and CFF fonts | Declined at load |

When letters form a ligature, layout places each intervening mark at the anchor for the corresponding
component. A mark after the whole ligature uses the last component. If the font supplies fewer rows of
anchors than there are components, layout uses the last row for the remaining components.

Typography references no other Axiotypic library. An application can measure text without Drawing or Plot.
