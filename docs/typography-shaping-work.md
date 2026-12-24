# Shaping work and acceptance tests

Use this register alongside the [production plan](typography-production-plan.md). It separates
the work that can proceed on recorded inputs from the changes requiring the adapted lookup
engine. All positions and widths below are in design units of the named font.

## Baseline

* **Selection.** The [50 run-level feature and language cases](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/feature-cases.json)
  passed in both versions of the hybrid prototype. Keep them as positive regression tests.
  The same nine rejection checks, 5,000 warm-cache comparisons and F# smoke client passed.
* **Difficult input.** The [earlier vectors](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shaping-cases.json)
  supply 26 default runs for each of Noto Sans and DejaVu Sans, plus four for Noto Sans Arabic. Raw comparison
  matched 14, 16 and 3 respectively. These 56 cases overlap other suites. Never add the
  totals together as a coverage figure.
* **Diagnostic experiment.** With the Unicode 18 variant, apply NFC separately to each
  extended grapheme, project each output cluster start back to its original UTF-16 start,
  then compare again. Results rose from **33 to 45 of 56**, with no previously matching run
  lost. This is a test of one hypothesis. It does not implement reversible source ranges,
  font-dependent normalization, caret stops or script-specific behavior.

Run `pwsh -File docs/typography-hybrid/Replay.ps1 -Unicode18` with the
[local inputs](typography-hybrid/README.md#replaying-locally). The raw and prepared results
must remain distinguishable. Compare IDs, UTF-16 starts, advances and offsets. Also test
ink, missing-glyph behavior, legal breaks and source ranges before judging a difference.

## Case register

[RunShaperTests](../typography/test/Axiotypic.Typography.Tests/RunShaperTests.cs) lists the runs whose raw comparison
differs. Every original difference appears once below. Counts refer to face and input combinations.
A test that changes width without changing the number of glyphs is as important as a failed
ligature. The reference shaper may use a zero-width placeholder glyph where our final API
uses a source-only span. Document that equivalence case by case.

| Owner | Raw differences | After diagnostic NFC | Affected text | Check that closes the case |
| --- | ---: | ---: | --- | --- |
| Unicode and source maps | 12 | 0 | `A\u0301` and `e\u0301f` in Noto only. Both fonts for `A\u0301V`, `A\u0323V`, `W\u0301o`, `a\u0301\u0304` and `fi\u0301`. | Preserve the original source spans and match reference positions with the real coverage-aware pipeline. |
| Shaping and joining | 4 | 4 | `f\u200Ci` and `f\u200Di` in both fonts | Respect ZWNJ and ZWJ effects on lookups, joins and breaks. Test ink, advances and source mapping. |
| Line layout | 2 | 2 | `12\u200B34` in both fonts | Zero-width space preserves a legal break where allowed. No visible ink or added width. |
| Line layout and positioning | 2 | 2 | `A\u00ADV` in both fonts | The unbroken run kerns across a hidden soft hyphen. A selected break reshapes the ends and measures the visible hyphen. |
| Font mapping and fallback | 2 | 2 | `A\uFE0FB` in both fonts | Resolve base and selector together. Avoid a spurious replacement glyph, extra advance or detached selector. |
| Arabic shaping and placement | 1 | 1 | Vocalized `العَرَبِيَّةُ` in Noto Sans Arabic | Verify shadda and vowel order, attachment offsets, final ink and original clusters in RTL output. |

The width discrepancies make good early integration tests. Noto `A\u00ADV` measured 1,561
against 1,199 in the unbroken reference. DejaVu measured 3,541 against 2,671. Noto
`A\uFE0FB` measured 1,889 against 1,289. The DejaVu selector case and the Arabic marks had
matching widths despite different glyph tuples.

## Independent workstreams

### Unicode properties and source mapping

Use [Meziantou.Framework.Unicode 2.0.19](https://www.nuget.org/packages/Meziantou.Framework.Unicode/2.0.19)
on `net11.0` throughout the pipeline. A separate C# check compared all 1,112,064 Unicode
scalars against the [Unicode 18 extracted data](https://www.unicode.org/Public/18.0.0/ucd/extracted/)
and [BidiMirroring.txt](https://www.unicode.org/Public/18.0.0/ucd/BidiMirroring.txt).
Recreate it in the production test suite before upgrading either provider.

| Property and test input | Historical shaper or runtime differences from Meziantou | Meziantou differences from Unicode 18 |
| --- | ---: | ---: |
| Canonical combining class, `DerivedCombiningClass.txt` | 34 | 0 |
| Joining type, `DerivedJoiningType.txt` | 92 | 0 |
| Mirrored scalar, `BidiMirroring.txt` | 10 | 0 |
| Mark predicate using `Mn`, `Mc` and `Me`, `DerivedGeneralCategory.txt` | 79 | 0 |

Exclude surrogate code points. Compare joining values by meaning because enum ordinals differ.
Use the original scalar when no mirror exists. Follow the UCD defaults for unlisted code
points. The counts can overlap. The historical shaper uses Unicode 17 tables and some runtime
categories, so the counts describe that combination. They do not establish a bug in either
version. The [20-file configuration](typography-hybrid/Unicode18.cs) removes this split.
Continue running the [normalization, script, bidi and break suites](typography-evaluation.md#unicode-evidence).

Deliver a mapped run with original UTF-16 boundaries, a scalar buffer, grapheme boundaries and
a relation from shaped clusters to one or more input spans. Retain original order for selection
and logical ranges even when combining marks move. Preserve the span of an invisible control
and the components of a ligature. Reject malformed UTF-16 at its original offset.

Use [canonical equivalence](https://www.unicode.org/reports/tr15/) where the selected face
and script permit it. Test a face containing only a composed glyph, one containing only the
base and mark and one needing fallback. Keep compatibility characters such as `²` and `µ`
intact. Test reordered marks, supplementary scalars, an initial combining mark and a cluster
that spans a requested style boundary. Use [grapheme boundaries](https://www.unicode.org/reports/tr29/)
as input to the policy. They do not define all shaping or caret boundaries.

### Joining, invisible controls and breaks

Establish a control record with the original range, lookup participation, visibility and break
opportunity. The shaping owner supplies lookup behavior. The layout owner chooses breaks.
The renderer consumes only final visible glyphs.

* Preserve ZWJ and ZWNJ through shaping. Test their effects separately for ligatures, Arabic
  joining and mark skipping. Assert that the pair surrounding ZWNJ cannot acquire an unintended
  ligature. Preserve the intended joining context around ZWJ. Test forced joins, transparent
  marks and paragraph edges.
* Apply [UAX #14](https://www.unicode.org/reports/tr14/) for break opportunities. In a single
  unbroken line, a soft hyphen must allow the appropriate contextual pair adjustment. A
  zero-width space has its own break semantics. For a chosen break, rerun affected shaping
  with line-end context, include any discretionary hyphen, remeasure and reconsider the break
  if it no longer fits. Test just below, exactly at and above the boundary.
* Resolve [bidi levels](https://www.unicode.org/reports/tr9/) on logical text before visual
  reordering. Apply line resets after fitting, order runs once, and preserve the shaper's
  within-run order. Assign mirroring to one layer. Exercise Hebrew with Latin numbers,
  nested isolates, brackets, trailing whitespace and disjoint selection rectangles.

### Variation sequences and fallback

Use [`cmap` format 14](https://learn.microsoft.com/en-us/typography/opentype/spec/cmap) for
registered base-selector pairs when present. Test explicit non-default mapping, default mapping,
absent sequence with a usable base, another supplied face supporting the sequence and a
missing base. Test both VS15 and VS16 and a supplementary selector. The first release can
report an unsupported presentation if a color-only face would be needed.

Try faces for the whole shaping unit. Select a compatible base representation according to
the caller's policy if no face supports the requested presentation. Retain the selector
in the source span, with a diagnostic for an unmet explicit request. Retry an Arabic joining
segment with context when an isolated fallback would change forms. Bound retries by supplied
faces and total work. Differentiate an expected invisible control from missing required ink.

### Mark attachment and script qualification

Use [Arabic mark rendering guidance](https://www.unicode.org/reports/tr53/) to construct
shadda, vowel and stacked-mark tests. Record the logical scalars, temporary rendering order,
glyph IDs after substitution, GDEF classes, selected anchors and parent links. Verify
[GPOS attachment](https://learn.microsoft.com/en-us/typography/opentype/spec/gpos) before
and after advance changes and RTL reversal. Avoid writing transient mark order back into
the source. Include Hebrew pointing and Latin stacked marks where ink may agree despite a
different order. Require an independent comparison at the same scale, font and direction.

The 56-case subset excludes the earlier Hebrew and Devanagari faces. Bring both Hebrew
vectors into the bidirectional suite. Gate Indic inputs with a tested unsupported-script
result until an appropriate syllable model, feature stages, reordering and review by a fluent reader exist.
Script support is a separate qualification from language selection.

## Deciding when a case is done

1. Keep a stable test identity comprising face hash, escaped UTF-16 input, script, direction,
   language, feature values and shaping mode. Preserve the original reference and historical
   actual output. New results must distinguish raw shaping from the complete public pipeline.
2. Add an isolated failing assertion before changing the responsible stage. Pair each real
   example with a constructed face or data fixture that varies only the relevant condition.
   Follow with a public API test and a rendered comparison where placement matters.
3. Accept an exact match, a reviewed semantic equivalence with explicit assertions or an
   unsupported result permitted by the capability matrix. Never hide a missing required glyph
   behind a matching `.notdef` tuple. A width match alone cannot close a case.
4. Report deltas per case. A newly broken input blocks release even if another fix keeps the
   total unchanged. Update an external reference only in a separate reviewed change with
   pinned inputs. Keep the oracle outside the normal .NET build and tests.

### The reference generator

The recorded runs were first produced with HarfBuzz 15.0.0 through harfbuzzjs 1.6.4, by a
script that was never committed. The [generator](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shape.py)
replaces it. It pins the same HarfBuzz 15.0.0 through `uharfbuzz` 0.57.0 in a locked uv project, checks each
font's hash and compares or rewrites the glyph arrays of both case files. It also records the
advance and a digest of the outline of every glyph.

```shell
cd typography/test/Axiotypic.Typography.Tests/ReferenceValues
uv run --locked shape.py
uv run --locked shape.py --write
```

The first form exits with an error on any difference and prints it. The second rewrites only the
recorded values and leaves the authored inputs as they are. The
[guide](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/README.md) describes the files, and the
[test fonts](../typography/test/Axiotypic.Typography.Tests/Fonts/README.md) are beside them.

On 22 December 2026 the first form ran against the pinned fonts on Linux x64 and reported **no
differences in all 114 recorded runs**, 64 in the shaping cases and 50 in the selection cases. The two
bindings to HarfBuzz 15.0.0 therefore agree on every run the plans rely on. Run the first form again
before using `--write`, and explain any difference before accepting it.
