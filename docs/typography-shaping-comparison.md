# OpenType shaping for Axiotypic.Typography

**Proposal after the experiments.** Use the hybrid described in the
[production plan](typography-production-plan.md). The [working adapter](typography-hybrid/README.md)
combines OpenFontSharp with a forked SharpAstro source subset and a language-aware
planner. The packaged pair remains a useful comparison. Its tested API cannot explicitly
request tabular figures (`tnum`) or disable standard ligatures (`liga`).

The measurements below describe the original comparison clients, before the current
feature planner and [Unicode 18 integration](typography-shaping-work.md#unicode-properties-and-source-mapping).

| Decision factor | Packaged SharpAstro | Our engine on OpenFontSharp | SharpAstro shaping source on OpenFontSharp |
| --- | --- | --- | --- |
| Font and shaping packages, excluding shared Unicode | Eight | One | One plus maintained source |
| Layout tables | Same face and shaping library | Public reader callbacks plus our own missing execution paths | Existing shaper reads table slices directly |
| Feature and language control | Fixed feature lists, default language system | Our choice, subject to the lookups we implement | Verified for selected languages and run-wide switches in the [hybrid trial](typography-hybrid/README.md) |
| Script support today | Default and Arabic shapers | Experimental Latin and Greek runs only | Same source and limitations as the packaged shaper |
| Updates | Test matched package upgrades | Track reader behavior and maintain shaping ourselves | Track two upstreams, generated Unicode data and a compatibility adapter |
| Best reason to choose | Fastest way to a well-tested first release | Long-term need for precise control of shaping policy and execution | Smaller package graph where upstream separation is unavailable |

The [earlier evaluation](typography-evaluation.md) covers the shared Unicode decision, five
font files and broader script tests. This comparison adds source inspection, a
[working C# experiment](typography-shaping-probe.cs), more difficult inputs and deployment
measurements. It adds no dependency to the solution.

## What SharpAstro brings in

The independent .NET 11 restore had one direct font dependency,
[SharpAstro.Fonts.Shaping 3.2.1951](https://www.nuget.org/packages/SharpAstro.Fonts.Shaping/3.2.1951).
It depends on [SharpAstro.Fonts 3.2.1951](https://www.nuget.org/packages/SharpAstro.Fonts/3.2.1951).
These target `net10.0` and carry MIT licenses. The other six packages contain Unlicense files.
The table shows the actual resolved graph, with the common `SharpAstro.` prefix omitted.

| Package and version | Reached from | Purpose in the wider font library |
| --- | --- | --- |
| [Png 4.0.2641](https://www.nuget.org/packages/SharpAstro.Png/4.0.2641) | Fonts | Embedded PNG bitmap strikes |
| [Color.Icc 4.0.2641](https://www.nuget.org/packages/SharpAstro.Color.Icc/4.0.2641) | Png | Image color profiles |
| [Svg 4.0.2641](https://www.nuget.org/packages/SharpAstro.Svg/4.0.2641) | Fonts | SVG glyph documents |
| [Vector 4.0.2641](https://www.nuget.org/packages/SharpAstro.Vector/4.0.2641) | Fonts, Svg | Vector scenes and paths |
| [Raster 4.7.2921](https://www.nuget.org/packages/SharpAstro.Raster/4.7.2921) | Fonts | Scan conversion |
| [Codecs.Abstractions 4.7.2921](https://www.nuget.org/packages/SharpAstro.Codecs.Abstractions/4.7.2921) | Png, Color.Icc, Vector, Raster | Shared types, including pixel colors. Raster raises the resolved minimum to 4.7.2921. |

The [font project](https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts/SharpAstro.Fonts.csproj)
combines reading, hinting, rasterization, image and scene support. Some public signatures
mention types from the other assemblies. Removing DLLs by hand or suppressing transitive
runtime assets can break consumers. A useful upstream split would put the face, raw tables,
metrics and outlines in a small core shared by shaping and separately packaged renderers.
Keep Axiotypic.Drawing independent of these implementation details.

The graph inspection found no additional native assets or direct P/Invokes. Both readers
include paths for compressed fonts. For our managed-only path check the input signature and
table directory before dispatch, reject compressed or unsupported faces and exclude embedded
image and SVG processing. Treat ordinary .NET runtime files separately when inspecting a
self-contained publish. Continue to check dynamic loading, transitive updates and the executed
code paths on each supported platform.

### What ships in a text client

These are **total bytes in the publish directory**, excluding PDBs. All clients read a supplied
font file and use the same Meziantou Unicode 18 layer. The baseline only prepares the text.
The other clients also shape, read outline point counts and return glyph tuples. Each column
has its own baseline because a self-contained publish includes the .NET runtime.

| Release client | Framework-dependent, untrimmed | Self-contained win-x64, full trimming | Added over trimmed baseline |
| --- | ---: | ---: | ---: |
| Shared baseline | 1,312,216 | 21,937,556 | 0 |
| Packaged SharpAstro | 2,381,897 | 22,164,404 | 226,848 |
| OpenFontSharp with experimental shaper | 2,223,151 | 23,014,675 | 1,077,119 |
| OpenFontSharp with adapted SharpAstro source | 2,316,847 | 23,027,333 | 1,089,777 |

The custom client saved 158,746 bytes in a conventional deployment. With trimming the packaged
SharpAstro client was **850,271 bytes smaller**. Its remaining font, shaping and codec abstraction
DLLs totaled 159,744 bytes. The OpenFontSharp client retained a 715,264-byte
`System.Text.Encoding.CodePages.dll`. The reader's
[name decoder](https://github.com/SmithSoft-Studios/OpenFontSharp/blob/4f4cc6a48b0c32cb251794776ad27bec01b57030/src/OpenFontSharp/Tables/NameEntry.cs)
can register the code-page provider for legacy names. A Unicode-only name option would be worth
investigating upstream. Unicode character mapping and name decoding are separate operations.

These measurements use SDK 11.0.101 and runtime 11.0.1 on Windows x64. They describe a narrow
console application. A library cannot assume its consumers enable [trimming](https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/trimming-options).
Another app may already use code pages or root additional rendering types. Startup time, memory,
other operating systems, Arm64 and Native AOT still need measurements.

## How much of a shaper does OpenFontSharp supply?

[OpenFontSharp 1.5.1](https://www.nuget.org/packages/OpenFontSharp/1.5.1) offers more than its
`BasicLatinShaper` convenience API. We can keep its reader and replace the orchestration.
The custom client uses public APIs only. It never reconstructs source positions from a finished
glyph sequence.

| Reader facility | Reuse | Work that remains |
| --- | --- | --- |
| `ReadWithOptions`, `GetGlyphIndex`, `GetAdvanceWidthFromGlyphIndex`, `GetGlyph` | Unicode mapping, unscaled metrics, glyph class and outlines | Lifetime, limits, coverage, variation sequences, missing-glyph policy and fallback |
| `ScriptList`, `FeatureList`, `LookupList` | Inspect default and named language systems, required features and lookup indices | Map language tags, choose script systems, schedule stages, deduplicate within stages and apply range-specific masks |
| [GSUB](https://github.com/SmithSoft-Studios/OpenFontSharp/blob/4f4cc6a48b0c32cb251794776ad27bec01b57030/src/OpenFontSharp/Tables.AdvancedLayout/GSUB.cs) `DoSubstitutionAt` and `IGlyphIndexList` | Delegate supported substitutions. Intercept single replacement, expansion and contraction. | Keep source ranges and ligature components, handle skipped marks and nested edits, advance the lookup cursor correctly and limit work |
| [GPOS](https://github.com/SmithSoft-Studios/OpenFontSharp/blob/4f4cc6a48b0c32cb251794776ad27bec01b57030/src/OpenFontSharp/Tables.AdvancedLayout/GPOS.cs) `DoGlyphPosition` and `IGlyphPositions` | Delegate selected pair and mark adjustments. Capture deltas and offsets. | Filter glyphs for each lookup, propagate attachment chains and handle unsupported or silently skipped operations |
| [GDEF](https://learn.microsoft.com/en-us/typography/opentype/spec/gdef) | Use public glyph classes where sufficient | Verify access to attachment classes, filtering sets and caret data. Read missing records from bounded table slices if necessary. |

There are material limits in this revision. GSUB contextual format 3 and reverse chaining have
unsupported paths. GPOS cursive attachment returns an unimplemented subtable whose positioning
method does nothing. GSUB's public lookup object lacks a general lookup-type property. The
positioning callback exposes a 16-bit input offset and signed 16-bit advance and offset values.
Keep source indices and accumulated adjustments at least 32 bits internally. Check conversions.
A preflight of requested lookup kinds, extension wrappers and flags is necessary for a dependable
capability report. A successful call alone cannot establish coverage.

Even basic fonts exercise this boundary. The Latin default system in the pinned Noto Sans face
references a chained-context lookup and a pair lookup with `IgnoreMarks` under `kern`. It uses
extension lookups for marks and filtering sets for `mkmk`. A plan that equates kerning with one
pair table will miss cases before we reach Arabic.

## What the working probe found

The reference is HarfBuzz 15.0.0, recorded separately using the [same procedure](typography-evaluation.md#shaping-evidence).
The [vectors](typography-shaping-cases.json) retain the original 28 runs. From those we took
the 20 Latin and Greek runs for Noto Sans and DejaVu Sans. The new `additionalCases` arrays
add 16 default-feature runs and two feature-control checks per face. We compared glyph IDs,
original UTF-16 cluster starts, advances and both offsets in sequence. Both published builds
gave the same match counts for each engine.

| Preparation of the 52 default-feature runs | SharpAstro | Our OpenFontSharp probe |
| --- | ---: | ---: |
| Original text, clusters reported at original grapheme starts | 30 | 25 |
| NFC applied to each grapheme, starts mapped back to input | 42 | 38 |
| Same NFC with an additional custom `IgnoreMarks` path for pair positioning | 42, already handles this flag | 40 |

These are deliberately difficult examples. Differences warrant inspection and exact matches
can include missing glyphs. The counts cannot be extrapolated to arbitrary fonts or scripts.
The simple NFC experiment assumes composition is suitable for the selected font. A general
engine must retain entire source spans, respect script rules and retry where the composed
form lacks coverage.

* **A useful control.** All four additional feature checks matched. Disabling `liga` in Noto
  `office` gave six glyphs in place of four. Disabling `kern` in `AV` changed A's advance
  from 599 to 639. SharpAstro's public entry point has no equivalent switches in this release.
* **A concrete cost of implementing lookup semantics.** In `A\u030DV` the combining vertical
  line interrupted pair selection. The initial client returned 639 for A. Giving that lookup
  a view of the original slots with GDEF marks skipped restored 599 and corrected the mark
  offset. This works for the specific PairPos flag. General filtered, non-contiguous ligature
  substitution needs a richer cursor and component map.
* **A remaining attachment problem.** Two DejaVu Sans stacked-mark examples still differed.
  In `x\u030D\u0308` the last mark offset was `(0, 422)` in the custom run and `(−90, 0)`
  in the reference. Assess anchor choice, attachment propagation and the resulting ink.
* **Shared work.** Both differed on five inputs in each face involving ZWNJ, ZWJ, zero-width
  space, soft hyphen and a variation selector. Some differences concern invisible glyph IDs.
  Others change width. For Noto `A\u00ADV` SharpAstro kept a 322-unit soft hyphen and lost
  the 40-unit kern. Preserve the break opportunity and emit a visible hyphen only at a chosen
  break. Keep joiners and selectors until they have affected shaping. A blanket deletion pass
  would lose their meaning.

## The source adaptation option

The [SharpAstro shaper](https://github.com/SharpAstro/Fonts.Lib/tree/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping)
has its own layout readers. Its public `ShapingFont.Create` takes a concrete `OpenTypeFont`.
There is no drop-in reader plug-in. In an isolated experiment we compiled the 36 shaping
source files plus `Tag.cs` and `BigEndianReader.cs` against a small compatibility layer.
OpenFontSharp supplied scalar-to-glyph mapping, horizontal advances and outlines. The adapter
read checked slices for GSUB, GPOS and GDEF from the original static sfnt bytes. We set
`SkipTableGroups = FontTableGroups.AdvancedLayout` to avoid parsing those tables twice.

The hybrid reproduced the packaged client's glyph tuples and point counts on the 52 inputs
with and without NFC. It removed the six graphics packages, but saved only 65,050 bytes in
the untrimmed application. The source experiment establishes feasibility. Shipping it would
require a maintained version boundary, license and provenance review, upstream test coverage,
Unicode regeneration and update policy. No upstream source or binaries were added to the
repository. Prefer an upstream table-source interface over maintaining a copy.

The [shape plan](https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/ShapePlan.cs)
is cached per face, script and direction. The default and Arabic shapers choose feature lists
and resolve the default language system. The lookup machinery already provides filtered
iteration, ligature components, context and reverse substitution, pair and cursive positioning,
attachment propagation and a nested lookup depth limit. Expanding the API would require adding
language and feature choices to plan selection and cache identity, plus per-glyph masks for
range overrides.

**Unicode version boundary.** The [generated tables](https://github.com/SharpAstro/Fonts.Lib/tree/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Ucd)
use Unicode 17.0.0. Giving it our own Unicode 18 itemized runs still leaves combining classes,
RTL mirroring and Arabic joining inside the shaper. It also uses runtime Unicode categories
for mark handling. This applies to the original hybrid as well. The [new replay](typography-hybrid/README.md#replaying-locally)
provides a separate `-Unicode18` mode to replace these lookups and check both configurations.

## What we would have to build

Keep [the public .NET API](typography.md#public-values) independent of the decision. Use one
immutable face identity for coverage, shaping and outlines. A caller supplies logical text and
a style. An internal plan receives a face, script, language, direction and features. A call
writes into per-operation scratch space and freezes the result with the original source ranges.

The following are **planning estimates in engineer-weeks** for an engineer familiar with OpenType.
They assume static TrueType, supplied trusted fonts, horizontal layout, one initial platform,
automated differential checks and review. They exclude general paragraph layout, rendering,
cross-platform release testing, untrusted font qualification and a comprehensive shaping engine.
The paths share the first row. The incremental rows are alternatives.

| Scope | Estimate | Evidence required before moving on |
| --- | ---: | --- |
| Common work for any provider | 3–6 | Bounded inputs, Unicode and source maps, font fallback, explicit capability errors, baseline metrics, paired C# and F# clients, replay and workload benchmarks |
| Integrate packaged SharpAstro | +1–3 | Correct delta addition, buffer reuse, supported controls and scripts documented, default-ignorable policy, published dependency audit |
| Maintain the source adaptation | +4–8 | Stable table adapter, correct lifetimes, upstream tests running, notices, repeatable update and data-generation checks |
| Implement a limited Latin and Greek shaper with OpenFontSharp | +6–12 | Supported lookup matrix, tested flags and mark chains, feature controls, diagnostics, allocation limits and a larger real-font corpus |
| Own a static TrueType reader in place of OpenFontSharp | +2–4, unmeasured | The same coverage, advances and outline points as the reader comparison on all five faces, bounded input and the load diagnostics |

### A reader trial before the first change

The reader is the one dependency we might not need. The first preview reads static TrueType
only. The [table probe](typography-evaluation.md#reading-fonts-and-outlines) already reads the
directory, `head`, `maxp`, `hmtx` and `cmap` formats 4 and 12 on its own, to check the candidate
readers. What it lacks is `loca` and `glyf`, with composite glyphs.

Give one engineer one week before the family skeleton lands.

1. Extend the probe to simple and composite outlines with checked spans and the planned limits.
2. Compare with OpenFontSharp on the five pinned faces: every mapped character, all 12,753
   advances, and the contours and points of every glyph, including the 5,755 composites.
3. Count the lines, the open defects and the days spent.

**Own the reader** if the week ends with parity on those faces and the remaining work fits the
lower half of the estimate. That removes a single-maintainer package and its imported files
under four licenses. In the [browser client](typography-skia-review.md#in-the-browser)
the trimmed reader was 243,993 bytes and the client also pulled in 695,065 bytes of framework
code-page tables. Find which reference keeps those during the trial.
**Keep OpenFontSharp** behind its adapter if composites, limits or diagnostics need more than
that. Record the result here either way.

### Result of the reader trial

**Recommendation: own the reader.** This waits for approval by the owner of the reader decision, who
is not named yet. Until then the other pages still describe OpenFontSharp.

The trial ran on 22 December 2026 on Linux x64. An AI assistant wrote and tested the reader in
less than a day, not the planned week, and no engineer has reviewed it. The reader is one file
with 284 lines of code, no package and no unsafe code. The trial added Inter to the five pinned faces.
The code is in the description of pull request [5](https://github.com/axiotypic/axiotypic-dotnet/pull/5).

| Check | Result |
| --- | --- |
| Character mapping | Every Unicode scalar gave the same glyph as OpenFontSharp in all six faces. HarfBuzz was not compared. |
| Advances | All 15,690 match both OpenFontSharp and HarfBuzz. |
| Outlines | All 15,690 match HarfBuzz exactly, including 7,636 composites. OpenFontSharp differs by one font unit for five DejaVu Sans glyphs. It ignores their left side bearing, which HarfBuzz applies. |
| Rare composites | The faces use only plain offsets, and scale four of 15,238 components. A constructed font with 109 composites covers the other forms. Its outlines match HarfBuzz to 0.0001 units. |
| Shaping | The [shaping prototype](typography-hybrid/README.md) gives the same 50 of 50 reference runs on our reader. |
| Damaged files | We cut short or altered 15,000 copies of five fonts. Each one loaded or failed with a named error. The slowest took 0.12 seconds. OpenFontSharp read 10,000 of them and threw `NullReferenceException` for 110, which an adapter would have to catch. |
| Limits | File size and point count each pass at the limit and fail one past it. DejaVu Sans nests components four deep. |
| Trimmed client | Our reader adds 13,312 bytes. OpenFontSharp adds 1,059,328, of which 724,992 are the framework's code-page tables. |
| Load DejaVu Sans | 0.11 ms, or 6.4 ms with every outline. OpenFontSharp takes 12.1 ms to load it. |

OpenFontSharp is the reference that keeps the code-page tables. The same client without it does
not contain them.

There are no open defects against these checks. Two choices need a decision in T5.

* **Scaled component offsets.** Engines disagree about a component whose offset is scaled with it.
  The trial follows HarfBuzz. FreeType and OpenFontSharp both give other positions. None of the
  six faces uses this form.
* **Damaged glyphs.** The trial checks the tables on load and each outline when it is requested. A
  font with one damaged glyph therefore loads, and only that glyph fails.

The remaining work is the public API and its documentation, a review by an engineer, the test
suite with the constructed font and damaged files, and runs on the other platforms. We judge
that this fits the lower half of the estimate, 2 to 3 weeks. That is a judgment, not a
measurement. We would also maintain the reader ourselves, including any later variable, CFF or
color font support.

The narrow prototype is small because it delegates lookups and leaves hard cases visible. A
general-purpose implementation entails several independently testable workstreams.

1. **Face and plan.** Read [scripts, language systems, required features and lookups](https://learn.microsoft.com/en-us/typography/opentype/spec/chapter2).
   Map BCP 47 language tags deliberately. Resolve script fallbacks, deduplicate and order lookup
   indices within each stage. Include feature values, ranges and later variation coordinates
   in cache identity where they affect the plan. Bound cache growth.
2. **Run data and execution.** Use `Rune`, UTF-16 ranges and owned or pooled contiguous
   buffers with short-lived spans. Retain glyph IDs, cluster and component identity, feature
   masks, GDEF classes and attachment parents. Bound nested calls, expansion and total work.
   Propagate identity through one-to-many, many-to-one and non-contiguous substitutions.
   Preserve ignored glyphs for later lookups.
3. **OpenType operations.** Qualify each delegated [GSUB](https://learn.microsoft.com/en-us/typography/opentype/spec/gsub)
   and [GPOS](https://learn.microsoft.com/en-us/typography/opentype/spec/gpos) operation against
   constructed fonts and reference runs. Fill gaps with checked table readers and targeted
   executors. Initialize advances after substitution, avoid double kerning and resolve
   mark-to-base, mark-to-ligature, mark-to-mark and cursive chains before scaling once.
4. **Script models.** Treat Arabic joining, mark reordering, mirroring, mixed bidi and line
   reshaping as a separate delivery. [Indic syllables, staged substitutions and reordering](https://learn.microsoft.com/en-us/typography/script-development/devanagari)
   are another project. Neither the limited client nor adopting this SharpAstro release
   delivers general Indic support. Budget additional months for broader coverage after a
   script-by-script gap analysis.
5. **Acceptance.** Compare original source spans, positions and ink for supported cases,
   including fallback and rotated plot labels. Test a text-only F# report, an axis with
   thousands of repeated ticks and a large set of distinct strings. Record cold load, time
   and allocations per warm run, retained cache bytes and published size. Use runtime-specific
   measurements before making a performance claim.

The adopted [delivery sequence](typography-production-plan.md#merge-order-and-dependencies)
starts source integration and fixture preparation in parallel. Keep this comparison as a
historical baseline and remeasure the integrated library before making deployment claims.

## Repeating the experiment

Use the [existing local inputs](typography-evaluation.md#replaying-the-comparison) and add
`OpenFontSharp.dll` from `lib/net10.0` of the 1.5.1 package to the same `lib` directory.
Only the Noto Sans Regular and DejaVu Sans font files are needed for this replay. It verifies
their hashes. The Unicode text files are used by the earlier F# tests.

To run the [C# probe](typography-shaping-probe.cs) without installing packages into the solution,
put this temporary project in `obj/typography-evaluation/replay/Replay.csproj`. The experiment
used standalone SDK defaults. Its temporary `obj/typography-evaluation/Directory.Build.props`
and `Directory.Build.targets` each contained only `<Project />`. Leave the repository build files
unchanged.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <AssemblyName>Replay.$(Engine)</AssemblyName>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <DefineConstants>$(DefineConstants);$(Engine);REPLAY</DefineConstants>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="../../../docs/typography-shaping-probe.cs" />
    <Reference Include="../lib/Meziantou.Framework.Unicode.dll" />
    <Reference Include="../lib/OpenFontSharp.dll" Condition="'$(Engine)' == 'OPEN'" />
    <Reference Include="../lib/SharpAstro.*.dll" Condition="'$(Engine)' == 'ASTRO'" />
  </ItemGroup>
</Project>
```

Run both variants from the repository root.

```powershell
$d = "obj/typography-evaluation"
foreach ($engine in "OPEN", "ASTRO") {
    dotnet run -c Release --project "$d/replay/Replay.csproj" -p:Engine=$engine -- docs/typography-shaping-cases.json "$d/data"
    if ($LASTEXITCODE) { throw "Probe failed for $engine" }
}
```

`N` applies NFC per grapheme. `NM` additionally enables the limited mark-skipping test.
`controls` compares the explicit feature settings only. Treat the reported differences as
items to investigate. The client omits production limits and uses simple lists, checked
conversions and a single lookup stage. Use only the pinned inputs.

The deployment experiment used separate isolated Release projects with the same client
source, implicit usings and `REPLAY` undefined. The normal entry point takes the font path
followed by arguments such as `latn|office|N`. Reference Meziantou.Framework.Unicode 2.0.19
in all variants. Use `ASTRO` with SharpAstro.Fonts.Shaping 3.2.1951, `OPEN` with OpenFontSharp
1.5.1, or neither for the baseline. The source adaptation used `ASTRO` with the compatibility
layer described above. Resolve actual package references for publishing. The loose DLL replay
does not measure the NuGet graph. Compare framework-dependent Release output with a separate
`-r win-x64 --self-contained true -p:PublishTrimmed=true -p:TrimMode=full` publish. Run each
published client and inspect the remaining assemblies, excluding debug symbols and input data.
