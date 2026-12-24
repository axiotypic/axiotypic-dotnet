# Typography in managed .NET

**Design proposal.** `Axiotypic.Typography` loads fonts supplied by a caller, resolves text into
glyphs, measures and places them, and maps the result back to the original text. A report generator
can decide where to wrap or align text without a surface. A formatter can examine advances and
coverage without drawing. [Drawing.Text](drawing.md#text-bridge) is the first renderer integration.
See the [family plan](drawing-typography-plan.md) for the dependency boundary and the
[provider evaluation](typography-evaluation.md) for measured results and the replay script.
The accepted [production plan](typography-production-plan.md) builds on the [hybrid prototype](typography-hybrid/README.md).
Use [our own reader](typography-shaping-comparison.md#result-of-the-reader-trial) for supplied
faces, the [forked SharpAstro subset](typography-upstream.md) for lookup execution and Meziantou
for Unicode. Keep them internal so the same C# and F# contracts survive a change of component.
See the [shaping workstreams](typography-shaping-work.md) for supported inputs, known differences
and acceptance tests.

## First independent use

Measure a right-aligned report column. The following proposed APIs work with ordinary streams,
strings and .NET values. The caller chooses a face and size once. No system fonts are consulted.

```csharp
using Axiotypic.Typography;

var face = FontFace.Load(fontStream);
var style = new TextStyle(face, size: 16);
string[] values = ["−12.5 °C", "0.0 °C", "124.0 °C"];
var lines = values.Select(value => TextLayout.SingleLine(value, style)).ToArray();
double width = lines.Max(line => line.Advance);
double[] offsets = lines.Select(line => width - line.Advance).ToArray();
```

```fsharp
open Axiotypic.Typography

let face = FontFace.Load(fontStream)
let style = TextStyle(face, size = 16.)
let measure (text: string) = TextLayout.SingleLine(text, style)
let lines = [| "−12.5 °C"; "0.0 °C"; "124.0 °C" |] |> Array.map measure
let width = lines |> Array.map (fun line -> line.Advance) |> Array.max
let offsets = lines |> Array.map (fun line -> width - line.Advance)
```

Right alignment above matches pen positions. To align visible edges, use each line's ink bounds.
To align decimal separators, use a source-position query once cluster mapping supports it. Avoid
measuring the prefix independently because kerning and ligatures can change at that boundary.

## A default face

A library that consults no system fonts needs an answer for the caller who has none to supply.
Ship one face in its own package, `Axiotypic.Typography.Fonts.DejaVuSans`. The text library
never references it. Plot does, for the calls that take no style.

```csharp
using Axiotypic.Typography.Fonts;

var style = new TextStyle(DejaVuSans.Regular, size: 16);
```

```fsharp
open Axiotypic.Typography.Fonts

let style = TextStyle(DejaVuSans.Regular, size = 16.)
```

* **Why this face.** In the [evaluation](typography-evaluation.md#reading-fonts-and-outlines)
  the tested DejaVu Sans maps 5,906 characters, including Greek, the mathematical minus and 539
  supplementary characters. Its ten scientific labels all matched the reference shaper. The
  tested Noto Sans has no minus sign, so `−12.5 °C` would need a second face.
* **What it costs.** The file is 756,072 bytes. It is an embedded resource, read once on first
  use. An application that never touches the package can trim it away. Confirm that in the
  trimmed client test.
* **What the license asks.** The [DejaVu license](https://dejavu-fonts.github.io/License.html)
  permits redistribution and embedding. A modified file must carry another name, so ship the
  file unchanged and pack the license with it. A subset would count as a modification.
* **What it fixes.** Output no longer depends on the machine. The same bytes draw the same
  labels on every platform and in the browser.

Bold and oblique faces can follow as further resources in the same package when a theme needs them.

## Public values

| Type | Owns or describes |
| --- | --- |
| `FontFace` | An immutable snapshot of supplied font data, face index, supported formats, design metrics, character coverage and outline lookup |
| `TextStyle` | Face, ordered [fallback faces](#fallback-faces), positive finite em size, direction, [language and features](#languages-and-features), and whether unsupported text is rejected or replaced |
| `FontFeature` | An OpenType feature tag and its value, 1 for on or 0 for off |
| `TextLine` | Original text, ink bounds, advance, ascent, descent, visual runs and diagnostics |
| `TextBounds` | Left, top, right and bottom, measured from the start of the baseline with y pointing down. Typography has its own type because `RectD` belongs to Drawing. |
| `GlyphRun` | One face and em size, the glyphs from left to right, and the `TextRange` of the original text that each one shows. Each script has a run of its own. |
| `TextRange` | A start and a length in UTF-16 units |
| `PositionedGlyph` | Face-local glyph ID, origin relative to the baseline, offset and advance |
| `GlyphOutline` | Ordered contours in unscaled font units with move, line, quadratic, cubic and close operations. No color or drawing types. |
| `TextDiagnostic` | A code, a message, a UTF-16 range and, where they apply, a script and the faces tried. Callers test the code and never the message. |
| `TextBlock`, later | Lines, baselines, paragraph level, height, width constraints and a logical-to-visual position map |

The [contract signatures](plotting-contracts/README.md) hold the types that Drawing and Plot use as C#
that compiles.

Expose `TextLayout.SingleLine` as the ordinary call. It throws a `TypographyException` that holds the
diagnostics. `TextLayout.TrySingleLine` returns the same diagnostics as values, for a missing glyph,
unsupported script, line break, invalid text or resource limit. F# reads its results by pattern. `FontFace.Load`
throws the same exception for a font that the library does not support.

```csharp
if (TextLayout.TrySingleLine(label, style, out var line, out var diagnostics))
{
    Console.WriteLine(line.Advance);
}
else
{
    foreach (var diagnostic in diagnostics)
    {
        Console.WriteLine($"{diagnostic.Code} at {diagnostic.Start}, length {diagnostic.Length}");
    }
}
```

```fsharp
match TextLayout.TrySingleLine(label, style) with
| true, NonNull line, _ -> printfn "%g" line.Advance
| _, _, diagnostics ->
    for diagnostic in diagnostics do
        printfn "%A at %d, length %d" diagnostic.Code diagnostic.Start diagnostic.Length
```

### Fallback faces

`TextStyle.FallbackFaces` holds the faces to try, in order, for text that the first face lacks.

```csharp
using Axiotypic.Typography.Fonts;

var style = new TextStyle(face, size: 16) { FallbackFaces = [DejaVuSans.Regular] };
```

```fsharp
open System.Collections.Immutable
open Axiotypic.Typography.Fonts

let style = TextStyle(face, size = 16., FallbackFaces = ImmutableArray.Create DejaVuSans.Regular)
```

* **A property and no type.** An earlier plan had a type `FontSet` for the faces and their rules. The only rule is the
  order, so a list says it all, as `Features` does. A type can come later if a rule needs more, such as one face for each
  script.
* **The whole cluster.** Layout chooses a face for a letter together with its marks and its variation selector. It tries
  each face at most once for each cluster, and a style takes up to 32 fallback faces. A face that comes again changes
  nothing. If a layout rule of the chosen face then loses a glyph, layout reports it and tries no other face.
* **Marks apart.** An invisible character such as a non-joiner starts a cluster of its own, and a mark can follow it. The
  letter then takes a face that has the mark too, if there is one.
* **Runs.** A run ends where the face changes. `GlyphRun.Face` gives the face of its glyphs. An invisible character stays
  in the face of the text before it, or of the text after it at the start of a run.
* **Height.** `TextLine.Ascent` and `Descent` are the largest over the faces that the line uses, with the first face
  always included. The height of a line can then depend on its text. The alternative is the largest over all the faces of
  the style. That would keep a column of labels even, but a tall fallback face would spread every line, also where no text
  needs it. A caller that wants even rows takes the largest values of its lines.
* **Features.** The first face must have each feature that the style turns on, whatever the text. Another face that lacks
  one uses its ordinary forms. A label with `tnum` therefore gets a minus sign from a second face at its own width.
* **The box.** With `Replace`, the first face supplies the box for a cluster that no face has.

### Languages and features

A style can name the language of its text and turn font features on or off. This one asks for the Serbian letter
forms and for digits of equal width, and turns ordinary ligatures off.

```csharp
var style = new TextStyle(face, size: 16)
{
    Language = "sr",
    Features = [new FontFeature("tnum"), new FontFeature("liga", 0)],
};
```

```fsharp
open System.Collections.Immutable

let style =
    TextStyle(
        face,
        size = 16.,
        Language = "sr",
        Features = ImmutableArray.Create(FontFeature "tnum", FontFeature("liga", 0))
    )
```

* **What a caller can change.** `kern`, `liga`, `clig`, `dlig`, `calt`, `locl`, `tnum`, `pnum`, `lnum`, `onum`, `zero`,
  `smcp`, `sups` and `subs`. Kerning, ordinary and contextual ligatures, contextual forms and the forms of the language
  are on unless the style turns them off.
* **What a caller cannot turn off.** A feature that the font requires for the script always runs. So does a lookup that
  another active feature shares with the one turned off.
* **What the style refuses.** Two choices that contradict each other, such as `tnum` with `pnum`, throw an
  `ArgumentException`.
* **What layout reports.** An unknown language, an unsupported feature or value, and a feature that is turned on but
  absent from the font. A known language without its own forms in the font uses the ordinary forms.

Four outcomes stay apart when a font runs its lookups. A lookup that does not match changes nothing. An operation that
the library lacks gives `UnsupportedLookup`, damaged data gives `UnsupportedFont`, and too much work gives
`LimitExceeded`.

### Ownership and lifetime

Supply read-only views of owned arrays and
synchronous span access for high-volume rendering. Use explicit names for array, span and stream
factories when overloads would be ambiguous in F#.

A loaded face stays valid after the input stream is closed. Copy only once. Reject input over a
configured byte limit before committing to large allocations. Represent a font instance by face
identity, collection index and, in later releases, normalized variation coordinates. Never key a
glyph by family name or by its numeric ID alone. Avoid retaining a large document through a tiny
text slice. A finished line owns the relevant text and holds references to its resolved faces.

## Coordinates and metrics

Keep outline coordinates in the font's design space with y increasing upwards. Line positions use
caller-selected logical units with y increasing downwards. Em size sets the conversion. For a
horizontal line placed at baseline origin `(bx, by)`, let `s = size / unitsPerEm`. A glyph with
pen position `(px, py)` and offset `(dx, dy)` in logical units maps a design point `(u, v)` to

```text
x = bx + px + dx + s × u
y = by + py + dy − s × v
```

Scale the advances and shaping offsets once when producing the line. The bridge scales and flips
only the raw outlines. Apply the picture transform last. Represent ascent and descent as positive
distances from the baseline, line gap separately, and ink as the union of positioned outline
bounds. Report logical advance including trailing whitespace. An empty line has zero advance and
no ink, with the selected face's line metrics. A space has advance but may have no outline.
`TextLine.InkBounds` is a `TextBounds?`, with no value when the line has no ink. A zero rectangle
at the origin would stretch any bounds that it is combined with.

The [standalone reference](drawing-typography-reference.fsx) uses a synthetic face at 1000 units
per em, size 20, baseline (40, 60) and advance 650. Its ink ranges from −50 to 550 in x and
−200 to 700 in y. Expect (39, 46) to (51, 64) in picture coordinates and the next pen at (53, 60).
A clockwise quarter turn around the baseline changes the ink bounds to (36, 59) to (54, 71).
Use this as a test for double scaling, wrong origin, lost negative bearings and inverted rotation.

## A staged text engine

### Font loading

Begin with a static, horizontal [OpenType face](https://learn.microsoft.com/en-us/typography/opentype/spec/otff)
containing TrueType outlines. Use [our own reader](typography-shaping-comparison.md#result-of-the-reader-trial)
for coverage, metrics and outline lookup. Keep one owned byte snapshot and supply its GSUB, GPOS
and GDEF slices to the adapted executor.
Verify concurrent use and lifetime after stream disposal. Keep platform font managers out
of this path.

Use the following checks to qualify the reader and its input limits.

* Parse the table directory with `ReadOnlySpan<byte>`, checked ranges and `BinaryPrimitives`.
  Use `head`, `maxp`, `hhea` and `hmtx` for dimensions and horizontal metrics. Resolve
  [`cmap`](https://learn.microsoft.com/en-us/typography/opentype/spec/cmap) formats 4 and 12 for
  BMP and supplementary mappings. Select a Unicode mapping deliberately. Detect a missing glyph.
* Use `loca` and [`glyf`](https://learn.microsoft.com/en-us/typography/opentype/spec/glyf) for
  empty, simple and composite glyphs. Reconstruct implied on-curve points, preserve contour
  direction and component transforms, detect cycles and bound expanded points and recursion.
  Validate against an independently described fixture including a counter and an accented glyph.
* Apply limits to input size, tables, lookups, glyph count, recursion, expansions and total work.
  Reject invalid offsets and unsupported forms with a table or glyph identifier. Skip hinting
  bytecode. Explicitly report unsupported CFF, variable, color and compressed faces until tested.
  Keep these features out of the initial reader cost estimate.

### Unicode, shaping and positioning

1. **Preserve the input.** Use UTF-16 offsets for the .NET API. Decode scalars using
   [`Rune`](https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-text-rune).
   Reject ill-formed input by default with its original range. If a shaping engine normalizes
   internally, maintain a map to the original input. Avoid silently replacing characters.
2. **Find boundaries.** Distinguish scalar, extended grapheme, shaping cluster and line-break
   positions. `A` plus a combining acute accent followed by U+1F4C8 occupies four UTF-16 units,
   three scalars and two graphemes. Use Meziantou's pinned Unicode data for breaks, scripts,
   normalization, bidi, mark handling, joining and mirroring. Verify the [four shaping
   properties](typography-shaping-work.md#unicode-properties-and-source-mapping) on upgrades.
   Keep `StringInfo` as a runtime comparison. Check
   [UAX #29](https://www.unicode.org/reports/tr29/) against the chosen Unicode version. A ligature
   can cover multiple graphemes. A single grapheme can yield several glyphs.
3. **Resolve runs.** Determine paragraph direction and embedding levels using
   [UAX #9](https://www.unicode.org/reports/tr9/). Itemize by level, style, language and
   [script extensions](https://www.unicode.org/reports/tr24/). Resolve inherited and common
   characters in context. Keep source order in storage and derive visual order per line.
4. **Select faces.** Choose a fallback for a complete shaping unit. Keep base letters, combining
   marks, variation selectors and joiner sequences together. Check the shaped result for missing
   glyphs. Handle invisible controls, variation selectors and discretionary breaks explicitly
   before interpreting a missing glyph as a request for fallback. Retry with another supplied
   face and context where needed. Bound retries. If no face
   can represent the run, report the range and faces tried. Allow a visible replacement only as an
   explicit option.
5. **Shape.** Apply the relevant script model and
   [OpenType layout](https://learn.microsoft.com/en-us/typography/opentype/spec/ttochap1) features.
   Preserve substitution and positioning results including glyph class, cluster spans, advances
   and offsets. Add each executor advance delta to the substituted glyph's horizontal
   advance. Convert to logical units once. Apply legacy kerning only where appropriate
   and never count the same pair twice. Arabic joining and Indic reordering require their own
   verified shaping coverage.
6. **Compose lines.** Start with a single line and reject hard breaks. Later, take break
   opportunities from [UAX #14](https://www.unicode.org/reports/tr14/), select a legal break
   fitting the available advance, reshape affected boundaries, recheck width and reorder each line.
   Define overflow and ellipsis policy. Never cut an atomic cluster or reverse the input string.

For repeated ticks, cache unscaled outlines by font instance and glyph. Cache shaping by text,
font set and version, size where relevant, script, language, direction, feature settings and Unicode
data version. Cache line layout separately by width and break policy. Keep caches bounded and owned
by the caller's context. Measure cold setup and repeated labels separately. Verify that evicting a
cache entry cannot change an existing layout.

## Scope and release evidence

| Stage | Claim only after verification | Cases that must pass |
| --- | --- | --- |
| First plotting integration | Single horizontal lines for the documented Latin and scientific repertoire, with explicit fonts and missing-glyph diagnostics | Digits, minus, decimal separators, Greek symbols, degree sign, spaces, default ligatures and kerning, overhang, composite accents, rotated labels and a fallback face |
| Broader text support | Bidirectional lines, mark positioning and supported script shaping, each listed by capability | Decomposed accents, Hebrew mixed with numbers, Arabic joining across contexts, missing marks, unsupported scripts and supplementary code points |
| Paragraph consumer | Width-constrained lines, alignment, trimming and hit testing | Bidi isolates, legal and forbidden breaks, soft hyphens, long words, multi-glyph clusters and logical selections with disjoint visual rectangles |
| Later | Additional scripts, font collections, variable instances, CFF, color glyphs or vertical text | Separate conformance and resource budgets for each format and writing system |

Treat the first repertoire as a proposed delivery sequence. Expose supported capabilities, and
report unsupported runs rather than rendering misleading text. A broader verified managed engine
can move features forward. Full Unicode coverage cannot be inferred from character coverage alone.

### What the first preview qualifies

"Latin and Greek" is too loose to release against. Qualify or decline each capability below by
name. The counts are the [recorded differences](typography-shaping-work.md#case-register) each
one must close.

| Capability | Preview | Evidence today, and what remains |
| --- | --- | --- |
| Precomposed Latin, Greek, digits and scientific symbols with default kerning and ligatures | Qualify | Ten of ten scientific labels and the 50 selection cases match |
| Decomposed accents and stacked combining marks | Qualify | The 12 recorded differences match in a complete line, in glyphs, positions and ink. Text from a clipboard or a file name often arrives decomposed |
| Run-wide features, with tabular and old-style figures, and named language systems | Qualify | 50 of 50, with nine rejections tested |
| Joiners, zero-width space and the soft hyphen on an unbroken line | Qualify | The 8 recorded differences match in a complete line. These characters add no ink, width or replacement glyph, and font rules still see them |
| Variation selectors | Qualify | The 2 recorded differences match in a complete line. A request for a form that no face has gives `UnsupportedPresentation` |
| Explicit fallback across supplied faces, including supplementary characters | Qualify | A test takes the minus sign of `−12.5 °C` from a second face, and another a double-struck letter |
| Cyrillic in the tested language systems | Qualify | Serbian and Macedonian forms are in the selection cases |
| Hebrew, Arabic and any right-to-left or mixed-direction line | Decline | 1 difference open in vocalized Arabic. The tests run from the first change and expect the diagnostic |
| Indic and other scripts that reorder or need a syllable model | Decline | No model yet. A fluent reader must review before any claim |
| CFF outlines, variable, color and collection fonts | Decline at load | Named in the unsupported-font diagnostic |

The preview therefore closes 22 of the 23 recorded differences and declines the last with
its script.

**A declined run stops the line.** `TextLayout.SingleLine` fails with the source range, the
script and the faces tried. It never returns a line with some glyphs missing or a string
shaped by a default path that is wrong for the script. A caller can ask for a visible
replacement glyph by setting `TextStyle.UnsupportedText` to `Replace`, and the line then lists
the replaced ranges. A letter and its marks are replaced together.

Some problems stop the line with either choice. They are a line break, a size that is too large or
too small, a language or a feature that is not supported, a damaged font, a layout rule of a kind
that the library lacks, and a limit on the work. A break means that the text is more than one line,
and the others are not about the text.

Some characters count as unsupported although the font may have them. One is a character that can
turn part of a line from right to left, even if it belongs to no script. Another is a control
character such as a tab, which never has a glyph. Private-use characters have no known script. A mark
that only other scripts use, such as a Hebrew point, makes the letter before it unsupported too.

A character that is invisible in a line needs no glyph. Examples are the zero-width joiner and
non-joiner, the zero-width space and the soft hyphen. Letters kern across one, and a font rule can name
it. As in HarfBuzz, a joiner lets the letters around it join, and a non-joiner keeps them apart. The line
then shows the font's space in its place, with no width, so that the character keeps its range. If a rule
makes a visible glyph from the character alone, the line reports it as a missing glyph. In a font with no
empty space glyph, the character joins the range of the glyph beside it. If there is no other glyph, the
line reports a missing glyph, unless the font has an empty glyph for the character itself.

A variation selector is invisible too. Layout looks for it together with the character before it, in the
character map of a face and not in its layout rules. It prefers a face with the pair to an earlier one
without it. If no face has it, the selector can still ask for nothing new. Outlines are plain, which is what the text
selector U+FE0E asks for. The emoji selector U+FE0F means something only after a character that Unicode
lists as an emoji. Any other selector asks for a special form. A request that no face can meet gives
`UnsupportedPresentation`. `Reject` stops the line, and `Replace` shows the ordinary form. HarfBuzz draws
the ordinary form and says nothing.

[Plot](plotting-api.md#errors-rendering-and-updates) passes both choices through.

Pin the [Unicode data](https://www.unicode.org/reports/tr44/) and matching tests together. Record
the version and [Unicode notices](https://www.unicode.org/copyright.html). Check the applicable
`GraphemeBreakTest`, `LineBreakTest`, `BidiTest` and `BidiCharacterTest` data and document any
tailoring. Use recorded expectations with known font bytes for glyph IDs, advances, offsets and
logical clusters. Compare to independent reference results with the same features and direction.
A screenshot alone cannot reveal an incorrect cluster map.

Use a small authored test font with known metrics plus redistributable real faces with recorded
provenance, licenses and checksums. Review rights for redistribution, embedding and outline export
separately. Supply test data with the tests. No build-time download, installed font or external
shaper should be required. Check or regenerate the recorded HarfBuzz runs with the
[uv-locked script](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shape.py),
outside the build. Benchmark font load, first line,
warm repeated labels, mixed runs, fallback and contour access separately. Test identical outcomes across both language consumers,
concurrent reads and trimmed publication.
