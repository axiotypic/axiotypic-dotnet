# Choosing a managed typography engine

**Record of the first trials.** They favored OpenFontSharp with a forked SharpAstro lookup engine
and a shared Unicode provider. A later [reader trial](typography-shaping-comparison.md#result-of-the-reader-trial)
replaced OpenFontSharp with our own reader, and the [production plan](typography-production-plan.md)
follows it.
Build the text model, font selection, layout and public APIs in [Axiotypic.Typography](typography.md).
The comparisons below describe the original published packages.

The [OpenType implementation comparison](typography-shaping-comparison.md) follows up with
source inspection, an experimental custom shaper, an adapted reader and measured application
sizes. It includes additional stress cases alongside the original 28 runs below.
The [hybrid experiment](typography-hybrid/README.md) tests 50 targeted language and feature
cases using a new planner with the existing SharpAstro lookup code.

| Responsibility | Choice after these trials | Limit or fallback |
| --- | --- | --- |
| Scalar decoding and indexing | .NET `Rune.DecodeFromUtf16`, spans and checked UTF-16 ranges | Reject malformed input at its original position. Use the same indexing in both languages. |
| Unicode properties, segmentation, normalization and bidi | [Meziantou.Framework.Unicode 2.0.19](https://www.nuget.org/packages/Meziantou.Framework.Unicode/2.0.19), specifically the `net11.0` asset, Unicode 18.0.0 | Keep the data version explicit. [Unicode.Bidi 0.4.0](https://www.nuget.org/packages/Unicode.Bidi/0.4.0) is a credible standalone bidi alternative. |
| Font reading and outlines | [OpenFontSharp 1.5.1](https://www.nuget.org/packages/OpenFontSharp/1.5.1) in Unicode mode, since replaced by [our own reader](typography-shaping-comparison.md#result-of-the-reader-trial) | Use one snapshot per face. |
| OpenType lookup execution | [Selected SharpAstro source](typography-upstream.md) with our run planner | Keep [SharpAstro.Fonts](https://www.nuget.org/packages/SharpAstro.Fonts/3.2.1951) and [SharpAstro.Fonts.Shaping](https://www.nuget.org/packages/SharpAstro.Fonts.Shaping/3.2.1951) as reference packages. |
| Everything that combines those algorithms | Build and test here | Own input limits, source mapping, script and style boundaries, fallback, line fitting, hit testing, diagnostics, caching and the drawing bridge. |

The packaged pair preserved the cluster starts we need, applied substitutions and positioning
and exposed the same design-space outlines as the independent reader. The hybrid retains the
lookup implementation and allows control over features and languages.

## Unicode evidence

The C# probe and [F# replay](typography-evaluation.fsx) used the [Unicode 18.0.0 test
data](https://www.unicode.org/Public/18.0.0/ucd/) and its [break tests](https://www.unicode.org/Public/18.0.0/ucd/auxiliary/).
These are results for the specified inputs on Windows with SDK 11.0.101. Counts describe different
kinds of checks and should be read separately.

| Check | Cases checked | Meziantou differences | Other comparison |
| --- | ---: | ---: | --- |
| [Extended grapheme boundaries](https://www.unicode.org/reports/tr29/) | 853 strings | 0 | `StringInfo.ParseCombiningCharacters` differed on 26 |
| [Default line-break opportunities](https://www.unicode.org/reports/tr14/) | 19,346 strings | 0 | No dictionary or language tailoring tested |
| [Normalization](https://www.unicode.org/reports/tr15/) | 20,171 explicit rows | 0 | All five inputs per row under NFC, NFD, NFKC and NFKD |
| [Script](https://www.unicode.org/reports/tr24/) | 172,873 explicitly listed code points | 0 | Compared property names |
| Script_Extensions | 741 explicitly listed code points | 0 | Compared sets of ISO 15924 codes |
| [BidiCharacterTest](https://www.unicode.org/reports/tr9/) | 91,707 strings | 0 | Unicode.Bidi also had 0 |
| BidiTest | 770,241 class sequence and direction combinations | 0 | Unicode.Bidi also had 0 |

For the class tests, substitute one representative character per bidi class and expand each
direction mask. Compare assigned levels and visual order after line resets, excluding entries
marked `x`. Check the resolved paragraph level where supplied. Convert UTF-16 indices back to
scalar indices for comparison. These tests cover the specified single-line outcomes. They do
not establish correct wrapping, mirroring in the shaper, font fallback or cursor movement.

For example, the Unicode 18 test expects no boundary between U+094D and U+0915. The tested
runtime split them. Treat this as a version-sensitive difference. Use [`Rune`](https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-text-rune)
for scalar decoding, and one versioned data source for decisions that depend on Unicode
properties. This also avoids mixing the host's normalization behavior with a different version
of grapheme or script data. Repeat the tests whenever the provider or SDK changes.

**Alternatives.** Unicode.Bidi is attractive for a bidi-only application. Adding it alongside
Meziantou would duplicate levels, reordering and version management. [BidiSharp 0.2.1](https://www.nuget.org/packages/BidiSharp/0.2.1)
advertises Unicode 6.3. [UnicodeInformation](https://www.nuget.org/packages/UnicodeInformation/2.7.1)
provides character data, leaving the algorithms to us. [ICU4N](https://www.nuget.org/packages/ICU4N/60.1.0-alpha.440)
offers a wider internationalization stack with a prerelease package and additional resources and
dependencies. Reconsider it if dictionary segmentation or locale services become a first-class
requirement. These last three were screened by scope and package metadata only.

## Reading fonts and outlines

Use supplied static TrueType faces first. The [fixture file](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shaping-cases.json)
pins every font by SHA-256. The C# probe read the table directory and big-endian fields directly,
independently of the candidate readers. It compared `head.unitsPerEm`, `maxp.numGlyphs`,
[horizontal advances](https://learn.microsoft.com/en-us/typography/opentype/spec/hmtx)
including the repeated final advance, and [character maps](https://learn.microsoft.com/en-us/typography/opentype/spec/cmap).
For Noto it checked every non-surrogate BMP value against platform 3, encoding 1, format 4.
For DejaVu it also checked format 12, platform 3, encoding 10, across all Unicode scalars.

| Static face | Units per em | Glyphs | Composite glyphs | Mapped scalars in the tested ranges |
| --- | ---: | ---: | ---: | ---: |
| Noto Sans Regular | 1,000 | 3,748 | 1,611 | 2,840 |
| Noto Sans Arabic Regular | 1,000 | 1,661 | 1,191 | 1,161 |
| Noto Sans Hebrew Regular | 1,000 | 149 | 37 | 145 |
| Noto Sans Devanagari Regular | 1,000 | 954 | 317 | 272 |
| DejaVu Sans | 2,048 | 6,241 | 2,599 | 5,906 including 539 supplementary |

* SharpAstro, OpenFontSharp in Unicode mode and [CosmoFonts.Core 1.4.2](https://www.nuget.org/packages/CosmoFonts.Core/1.4.2)
  agreed with the selected character maps and all 12,753 horizontal advances. All three reported
  the expected glyph counts and em sizes.
* SharpAstro and OpenFontSharp agreed on ordered point coordinates and contour endpoints for
  every glyph, including 5,755 composites. Simple glyph point counts and endpoints also matched
  the raw [`glyf` records](https://learn.microsoft.com/en-us/typography/opentype/spec/glyf).
  This comparison leaves on-curve flags, implied points, filled outlines, unusual component
  transforms and hinting unverified.
* OpenFontSharp's default lookup filled 37 unmapped DejaVu control codes from other encodings.
  `ReadWithOptions` with `CharacterMapMode.Unicode` eliminated the differences. Use
  `AlignCompositePoints = true` and `RetainOriginalFontData = false` for this trial. Supply an
  owned seekable stream because the reader closes it. Use its glyph translator for curves.
* The published [Typography.OpenFont 1.0.0](https://www.nuget.org/packages/Typography.OpenFont/1.0.0)
  threw `OverflowException` on this Devanagari face and introduced a second
  `System.Numerics.Vector2` definition in the .NET 11 comparison. An assembly alias isolated
  it in the probe. Those observations apply to this binary. [LayoutFarm's repository](https://github.com/LayoutFarm/Typography)
  and its descendants should be assessed at their own revisions.

A practical consequence for plotting is that the tested Noto Sans file maps U+2212 to glyph zero.
The tested DejaVu Sans maps it to glyph 3228 with advance 1716 at 2048 units per em. With
a 16-unit em the advance is **13.40625** logical units. Test `−12.5 °C` with both faces
in that order. Preserve the minus, select the second face for the missing symbol, scale each
face independently and measure the final runs. Include a single-face failure test for range
`[0, 1)`. A silent ASCII hyphen substitution would change both the label and its width.

## Shaping evidence

The [28 recorded runs](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shaping-cases.json)
use HarfBuzz 15.0.0 via
[harfbuzzjs 1.6.4](https://github.com/harfbuzz/harfbuzzjs) as a one-time independent reference.
The comparison used the same bytes, horizontal direction and script per run, language `und`,
default features, UTF-16 input and design units. No fallback was applied. Compare glyph ID,
UTF-16 cluster start, x advance, x offset and y offset in output order. SharpAstro returns
**advance deltas**. Add the substituted glyph's `hmtx` advance exactly once.

| Runs | Exact SharpAstro matches on unmodified input | What the differences mean |
| --- | ---: | --- |
| Noto Sans, Latin and symbols | 8 of 10 | `A\u0301` and `e\u0301f` stayed decomposed. Both matched after targeted NFC with the original offsets restored. |
| DejaVu Sans, scientific labels, Greek and supplementary text | 10 of 10 | Includes `μ ± 2σ`, `10⁻³`, `A𝔸B`, `A😀B` and the mathematical minus. |
| Noto Sans Arabic | 3 of 4 | Joining and lam-alef worked in the simple examples. The vocalized run differed in stacked mark order and placement. |
| Noto Sans Hebrew | 1 of 2 | In the pointed word two marks exchanged output order with their offsets. Inspect visual equivalence before judging it incorrect. |
| Noto Sans Devanagari | 0 of 2 | `कि` needs pre-base vowel handling and `क्षि` also needs conjunct shaping. Indic and Universal Shaping Engine scripts are outside this provider's stated scope. |

An exact match can include a missing glyph. A different sequence can produce equivalent ink.
Use the **22 of 28** result to identify runs for review. It cannot establish script coverage. Two small NFC
experiments brought the comparison to 24. A general solution must preserve ranges through
composition, decomposition and mark reordering. Use canonical equivalents only where the
selected font can render them and the script model allows them. Avoid global compatibility
normalization. It can turn a superscript into an ordinary digit.

Three examples determine the adapter contract.

* For `office` in Noto Sans, the four glyphs have IDs `82, 1654, 70, 72` with starts
  `0, 1, 4, 5`. The `ffi` glyph owns `[1, 4)`. A glyph index cannot stand in for a text index.
* For `x\u0301` the base and mark share cluster zero. The mark has zero advance and an
  x offset of 6 design units. Preserve both glyphs and the shared range.
* For `A📈B`, this Noto face has one missing glyph at start 1. The next start is 3.
  For `سلام` the visual starts are `3, 1, 0`. Compute ranges in logical order, then
  associate glyphs with those ranges. Never infer a length by subtracting adjacent visual starts.

### Why the other shapers fall short

| Implementation | Evidence and decision |
| --- | --- |
| [OpenFontSharp BasicLatinShaper](https://github.com/SmithSoft-Studios/OpenFontSharp) | With `EnableGposPositioning = true`, `AV` and `office` matched glyphs and positions. There is no cluster array. `A📈B` produced two missing glyphs for one scalar. Keep it for comparison only. |
| [CosmoFonts.Core](https://www.nuget.org/packages/CosmoFonts.Core/1.4.2) | The `IGlyphRenderer` callback preserves useful glyph IDs. It reported start 2 for B in `A📈B` and 1 for f in `e\u0301f`. Both need a map back to the original UTF-16 string. Its decomposed accent results also changed under invariant globalization. The callback comparison covered IDs and clusters only. |
| [Typography.GlyphLayout 1.0.0](https://www.nuget.org/packages/Typography.GlyphLayout/1.0.0) | With OpenType positioning and ligatures enabled it formed `ffi`, but returned advance 639 for A in Noto `AV` against 599 in the reference. The published pair also has the reader issues above. |
| [SixLabors.Fonts](https://www.nuget.org/packages/SixLabors.Fonts/3.2.1), [Nedev.Fonts](https://www.nuget.org/packages/Nedev.Fonts/1.0.0), [PeachDrawing.Text](https://www.nuget.org/packages/PeachDrawing.Text/0.10.2) | The inspected packages declare native imports including CoreText. Peach also declares fontconfig and CoreFoundation. Exclude these binaries even if a memory-only path might avoid the calls. Revisit a separately packaged managed core. |
| [HarfBuzzSharp](https://www.nuget.org/packages/HarfBuzzSharp/15.0.0.100), [RichTextKit](https://www.nuget.org/packages/Topten.RichTextKit/0.7.178) | Their dependency graphs include native assets. Keep HarfBuzz solely as a source of externally recorded expectations. |

### Managed deployment

Meziantou's MIT-licensed `net11.0` assembly had no package dependencies, direct native imports
or compression type references in this inspection. Its `net10.0` asset declared a kernel32
import. Record the exact target asset in the dependency checks. Unicode.Bidi's `net10.0`
assembly also passed the direct import screen.

The SharpAstro pair targets `net10.0`. The two MIT packages bring six additional assemblies
for PNG, raster, SVG, vectors, ICC and codec abstractions. The inspected graph had no direct
native imports. A fresh C# process measuring the five static faces, reading all their outlines
and shaping the sample runs loaded only Meziantou and the two font assemblies outside the
framework and probe. No `System.IO.Compression` assembly appeared in the load delta. The other
packages still matter for restore, publishing, updates and license review.

The eight SharpAstro DLLs totaled 1,062,400 bytes, including 537,088 bytes for those six
dependencies. OpenFontSharp alone was 905,216 bytes. The difference is **153.5 KiB** before
adding a replacement shaper. Meziantou adds the same 1,229,824 bytes to either option.
These are untrimmed assembly sizes. The [Windows publish comparison](typography-shaping-comparison.md#what-ships-in-a-text-client)
found that trimming reversed the size advantage. Resident memory and cold start still need
separate measurement. Package count alone is a weak reason to maintain a shaper ourselves.

Both candidate reader stacks reference compression APIs. Reject compressed containers before
dispatch and allow only vetted static sfnt tables and outlines. Disable embedded image and SVG
processing. Inspect actual call paths, dynamic loading and the pinned dependency closure.
Compare trimmed and AOT publications of a measure-only client to an empty client on each
supported platform. This small Windows experiment cannot certify those properties. Review
[OpenFontSharp's notices](https://github.com/SmithSoft-Studios/OpenFontSharp/blob/main/LICENSE.md)
for imported code separately from its original MIT code. Keep font redistribution and embedding
rights separate from engine licensing.

## What to build and in what order

1. **Own the face and resource contract.** Accept bytes or a caller-owned stream, impose size
   and work budgets, snapshot the input and inspect the directory with `BinaryPrimitives` before
   the backend runs. Initially admit trusted, static TrueType files with horizontal metrics.
   Require bounded table reads, composite expansion, lookup execution and allocations before
   accepting arbitrary input. Verify concurrent reads, lifetime after disposal of the input,
   cold load cost and warm cache size. Keep provider state internal.
2. **Own the source map.** Keep original UTF-16 ranges, scalar starts, grapheme boundaries,
   transformed-to-original spans, bidi levels and shaping clusters separately. Use the provider's
   script data and bidi levels. Resolve Common and Inherited characters, styles, language,
   paired punctuation and fallback in context. Intersect the boundaries without splitting
   a shaping unit. Defer visual ordering to the line. Respect the shaper's within-run order.
3. **Own the shaping adapter.** Pass logical text, script, direction and the chosen face once
   per run. Preserve context across retry boundaries. Return immutable glyph values with signed
   offsets and logical source spans. Use one scratch buffer per active operation. Copy the
   result before reuse. Retry missing clusters, expanding to a joining word or syllable when
   required. Never accept glyph zero as success for a required character.
4. **Own the line and public APIs.** Supply [the same typed contracts](typography.md#public-values)
   to C# and F#. Expose a structured error and an F# `Result` convenience. Keep providers,
   borrowed buffers and platform handles out of public types. Handle baseline alignment,
   ink versus advance, visual order, wrapping, truncation, caret stops and selection here.
   Drawing.Text needs only the resolved runs and contours.
5. **Publish capabilities by evidence.** Start with horizontal scientific labels using explicit
   fonts and the verified Latin and Greek repertoire. The packaged `Shaper.Shape` has no
   language or per-feature argument. Our [hybrid planner](typography-hybrid/Planning.cs)
   supplies those controls. Check mixed bidi lines, mark attachment and joining boundaries
   independently. Return an unsupported-script diagnostic for unqualified runs.

The first three pieces can progress in parallel against the recorded inputs and a synthetic
face. Integrate with two small clients, a C# plot axis and an F# report column. Require both to
agree on the measured minus label, supplementary indices and ligature spans. Benchmark those
clients on cold start, thousands of repeated ticks and distinct labels before release.

Qualify the selected [GSUB](https://learn.microsoft.com/en-us/typography/opentype/spec/gsub)
and [GPOS](https://learn.microsoft.com/en-us/typography/opentype/spec/gpos) paths independently.
An unsupported lookup affecting the requested run must produce a diagnostic. Avoid paying for
two parsers on each face or undertaking a general OpenType, Unicode or Indic implementation
to ship chart labels.

## Replaying the comparison

The [optional F# script](typography-evaluation.fsx) checks the primary Unicode provider and
compares unmodified runs from the original packaged pair to the [recorded vectors](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shaping-cases.json).
It reads local inputs and runs independently of the solution. It reports shaping differences
for review and fails on Unicode mismatches or changed font hashes. The alternative engines,
raw table comparisons and two NFC experiments were separate C# probes.

* Place the Meziantou `net11.0` assembly and the SharpAstro `net10.0` assemblies in a local
  `lib` directory. For the graph reviewed here, use Fonts and Fonts.Shaping 3.2.1951,
  Raster and Codecs.Abstractions 4.7.2921, and Png, Svg, Vector and Color.Icc 4.0.2641.
  The [NuGet packages](https://www.nuget.org/packages/SharpAstro.Fonts/3.2.1951#dependencies-body-tab)
  can be opened as ZIP files. No installation into this solution is necessary.
* In a local `data` directory put `BidiTest.txt`, `BidiCharacterTest.txt`, `NormalizationTest.txt`,
  `Scripts.txt` and `ScriptExtensions.txt` from the [18.0.0 UCD](https://www.unicode.org/Public/18.0.0/ucd/),
  plus `GraphemeBreakTest.txt` and `LineBreakTest.txt` from [auxiliary](https://www.unicode.org/Public/18.0.0/ucd/auxiliary/).
  The script checks the hashes of the fonts but not of these files.
* In the same directory put the four Regular files from [Noto's hinted TrueType folders](https://github.com/notofonts/noto-fonts/tree/main/hinted/ttf)
  and [DejaVuSans.ttf from Matplotlib v3.10.7](https://github.com/matplotlib/matplotlib/blob/v3.10.7/lib/matplotlib/mpl-data/fonts/ttf/DejaVuSans.ttf).
  Check the exact filenames and hashes in the vectors. Keep the fonts and downloaded binaries
  outside version control.

From the repository root, with these two directories under `obj/typography-evaluation`, run

```powershell
dotnet fsi --warnaserror+ --lib:obj/typography-evaluation/lib `
    -r:Meziantou.Framework.Unicode.dll -r:SharpAstro.Fonts.dll -r:SharpAstro.Fonts.Shaping.dll `
    --exec docs/typography-evaluation.fsx obj/typography-evaluation/data
```

The F# replay needs no JavaScript, WebAssembly, system font or native shaping library. Regenerate
expectations only as a separate, reviewed change. Keep the reference version, script, direction,
features, cluster convention and font bytes fixed when comparing providers.
