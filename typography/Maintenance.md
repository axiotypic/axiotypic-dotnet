# Maintaining Typography

Work from the root of a full clone with the SDK in [global.json](../global.json). The tests use the fonts and
reference answers in the checkout. Load only trusted fonts. No installed font or separate SharpAstro tree is needed.

## Check the checkout

```shell
dotnet build typography/typography.slnf
dotnet test --solution typography/typography.slnf --no-build
cd typography/test/Axiotypic.Typography.Tests/ReferenceValues
uv run --locked shape.py
cd ../../../..
```

Use [uv](https://docs.astral.sh/uv/) for the independent reference check. It installs the pinned tools on first use.
The .NET tests themselves need no Python. After changing code, omit `--no-build` or build again.

## Follow a line

Start in [the library](src/Axiotypic.Typography). Paths in the table below start in its `Internal` directory.
Fork paths start in `Internal/SharpAstro/SharpAstro.Fonts.Shaping/`.

| Step | Where to look |
| --- | --- |
| Load the trusted face | `FontFace.cs` in the library root calls the reader. `Fonts/FontTables.cs` bounds table slices. `Fonts/CharacterMap.cs` maps scalars and variation sequences. `Fonts/HorizontalMetrics.cs` supplies advances and `Fonts/OutlineReader.cs` reads outlines. |
| Enter layout | `TextLayout.cs` calls `Layout/LineBuilder.cs`. Check the style, line breaks, replacement policy and limits here. |
| Split text | `Unicode/SourceText.cs` finds graphemes and script runs. `Unicode/UnicodeLookup.cs` supplies properties. Positions and lengths refer to the original UTF-16 string. |
| Choose the face | `Layout/LineBuilder.Fallback.cs` tries whole clusters, then joins adjacent choices. `Shaping/MappedRun.cs` and `Shaping/GraphemeNormalizer.cs` keep the source ranges when they compose, reorder or resolve selectors. |
| Choose features | `Planning/ShapePlanner.cs` and `Planning/OpenTypeTags.cs` select script, language and features. `Shaping/FaceShapingFont.cs` adapts the face to the fork. |
| Place glyphs | `Shaping/RunShaper.cs` drives the fork. In the fork, `Shaper.cs` and `Shapers/ShaperBase.cs` use `ShapeBuffer.cs` and `Otl/LookupRunner.cs`. `Otl/GsubApplier.cs` substitutes glyphs and `Otl/GposApplier.cs` adjusts positions. |
| Return the line | `RunShaper.cs` handles hidden glyphs. `LineBuilder.cs` scales the pen, offsets and ink for each face. Inspect `TextLine.Runs`, glyph ranges and diagnostics before following `Drawing.Text` into paths. |

## Read a failure

Under [the tests](test/Axiotypic.Typography.Tests), start with `RunShaperTests.cs`. The raw comparison deliberately
preserves the prototype's 23 differences. The mapped comparison allows only the declined vocalized Arabic case.
Feature and language requests have a separate comparison. Narrow a failure with

```shell
dotnet test --project typography/test/Axiotypic.Typography.Tests --filter-class Axiotypic.Typography.Tests.RunShaperTests
```

The assertion prints a list of differing cases. Find each added pair of font and text, even if the console
makes two strings look identical. The JSON escapes invisible characters. To see them, search by font name
and compare the text one UTF-16 unit at a time in the debugger. Check the source ranges before comparing glyphs.

Find the font and exact text in `ReferenceValues/shaping-cases.json` or `feature-cases.json`. Check the script,
direction, language and features. Each tuple is a glyph ID, UTF-16 cluster start, horizontal advance, x offset and
y offset. The last three values are font units. Compare the first differing tuple in `ShapeMapped` with `ShapeRaw`
before trying layout. A different ID suggests mapping or substitution. A wrong advance with the right ID suggests
metrics or positioning. If both agree, check size, scaling, fallback and source ranges in `TextLayoutTests.cs`
and `PreviewTests.cs`. Also run the Drawing and Plot suites when positions change.

Never update a reference to silence a failure. To reproduce a deliberate change, follow the
[reference guide](test/Axiotypic.Typography.Tests/ReferenceValues/README.md). In its directory compare first,
then run `uv run --locked shape.py --write`, inspect the diff and compare again. Isolate reference changes in a
separate pull request. For a changed font verify its hash, license and provenance in the
[font inventory](test/Axiotypic.Typography.Tests/Fonts/README.md).

## Trace or change the fork

[PROVENANCE.txt](src/Axiotypic.Typography/Internal/SharpAstro/PROVENANCE.txt) identifies the original files and
hashes. Commit `ea146225` imported them and `f6a24058` adapted them to the build. Read subsequent commits with
their tests. Omit the path on `git show` to see the tests and the explanation alongside each change.

```shell
git log --oneline f6a24058..HEAD -- typography/src/Axiotypic.Typography/Internal/SharpAstro
git diff f6a24058..HEAD -- typography/src/Axiotypic.Typography/Internal/SharpAstro
git show a884622d -- typography/test
```

Read the [fork policy](../docs/typography-upstream.md) before a release or on news of a relevant fix. Reproduce
a shared defect in a failing test, port the smallest fix by hand and cite its upstream commit. Keep new code
outside the fork unless it changes fork logic. Check the notices and package with
`dotnet run --project eng/src/Axiotypic.Engineering -- check-family typography`. Explain changes in advances even
when signatures stay the same. Revert regressions and release a new shared version.

For a Unicode update, check the managed assembly and notices for the target framework, change the central package
pin, then review the properties, normalization and segmentation used by `UnicodeLookup` and `SourceText`. Update
the Unicode fixtures, their hashes and version assertions deliberately. Run the checks above and record any
differences, keeping font and shaper changes separate. If upstream stops, retain the pinned inputs and maintain the
fork locally. Assess a replacement against the same cases and cost before changing providers.

## Source review

Reviewed December 27, 2026. Review again by June 27, 2027, before any earlier release and on relevant fixes.

- [SharpAstro 3.2.1951](https://github.com/SharpAstro/Fonts.Lib/compare/65775137a7d716babd806a7e3e2272225644741b...c92076b36eac9e275f97aa0edf76e6340724d872)
  was pinned at the December 19 revision, eight days old. The ten later commits cover color rendering, tint,
  distance field measurements, tests and documentation. None changes a copied file. Keep the MIT notice with the fork.
- [Meziantou.Framework.Unicode 2.0.20](https://github.com/meziantou/Meziantou.Framework/tree/653a199b592532d75d99e669efd78a4973e69b31/src/Meziantou.Framework.Unicode)
  came from December 24, three days earlier. It includes the
  [changes since 2.0.19](https://github.com/meziantou/Meziantou.Framework/commit/bf064dfd6000b3a7f64e42f3af9584068d8d0309)
  to names, normalization speed, dictionaries, line breaking, hyphenation and notices. No later change to the
  Unicode project appeared through `f12d81a8`. This preview uses Unicode 18 properties and supplies no dictionary
  or hyphenation service. The dependency carries its own [Unicode notice](https://www.unicode.org/license.txt).
- The unchanged DejaVu Sans 2.35 file comes from
  [Matplotlib 3.10.7](https://github.com/matplotlib/matplotlib/tree/v3.10.7/lib/matplotlib/mpl-data/fonts/ttf),
  dated October 8, 2025, about 14 months earlier. Verify its hash against the font inventory and keep the
  [font license](src/Axiotypic.Typography.Fonts.DejaVuSans/LICENSE.txt) in the font package.
- The unchanged Noto Sans Math 3.000 file, without hints, comes from the
  [Noto font repository](https://github.com/notofonts/notofonts.github.io/tree/08a5a5754f1c3f50860e46818dcc46c8f0878099/fonts/NotoSansMath/unhinted/ttf).
  Its license text comes from the [source of the font](https://github.com/notofonts/math/blob/main/OFL.txt). Verify its
  hash against the font inventory and keep the
  [font license](src/Axiotypic.Typography.Fonts.NotoSansMath/LICENSE.txt) in the font package.
