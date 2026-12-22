# Shaping with OpenFontSharp and the SharpAstro lookup engine

**This combination works.** OpenFontSharp can own the face, metrics and outlines. A small
selection layer can choose a script, language system and features. SharpAstro's existing
lookup code can then perform substitution, positioning and Arabic joining without dependencies
on the SharpAstro graphics packages.

**The [production plan](../typography-production-plan.md) follows this approach, with [our own
reader](../typography-shaping-comparison.md#result-of-the-reader-trial) in place of OpenFontSharp.** See the
[rules for owning the fork](../typography-upstream.md) and [shaping case register](../typography-shaping-work.md).
The [deployment comparison](../typography-shaping-comparison.md#what-ships-in-a-text-client)
shows that fewer dependencies do not guarantee a smaller trimmed application.

This is an opt-in research client outside the solution. It requires a pinned source revision.
The published SharpAstro shaping DLL takes its own concrete font type and has no hook for
a replacement planner. Referencing that DLL would restore the unwanted dependency graph.

## What worked

The [replay](Replay.ps1) compiles selected files from
[SharpAstro Fonts.Lib at the revision behind 3.2.1951](https://github.com/SharpAstro/Fonts.Lib/tree/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping)
with [OpenFontSharp 1.5.1](https://www.nuget.org/packages/OpenFontSharp/1.5.1) on .NET 11.
The output contained just `Trial.dll` and `OpenFontSharp.dll` as application assemblies.
The first includes the selected shaping source. The runtime remains a normal .NET dependency.
This describes the original control. The production-oriented `-Unicode18` variant uses the
[shared Unicode provider](../typography-evaluation.md#unicode-evidence) as a second managed
dependency and compiles only the 20 core files in the [source manifest](upstream.json).

The [C# checks](Probe.cs) matched **50 of 50 targeted HarfBuzz runs** on four static faces.
The comparison includes glyph IDs, original UTF-16 cluster starts, x advances and x/y offsets
in output order. All 5,000 parallel repetitions of these warm plans matched, nine invalid
requests were rejected and an [F# client](Client.fsx) consumed the same compiled code.

| Input and face | Request | Observed result in design units |
| --- | --- | --- |
| `0123456789` in Inter Regular 4.1 | `tnum=1` | Every digit advances 1,328. The default widths range from 833 to 1,323. |
| `01` in Noto Sans | `pnum=1` | Advances change from 572 and 572 to 584 and 441. Here tabular figures are already the default. |
| `AV` in Noto Sans | `kern=0` | A advances 639 instead of 599. |
| `office` in Noto Sans | `liga=0` | Six glyphs. Default shaping gives four, with `ffi` covering three source characters. |
| `б` in Noto Sans, Cyrillic | `sr` or `mk` | Glyph 2090. Default Cyrillic and Serbian with `locl=0` give 457. |
| `Şţ` in Noto Sans, Latin | `ro` | The font localizes cedilla forms to comma-below forms without modifying the input text. |
| `۴۶۷` in Noto Sans Arabic | `ur`, RTL | Urdu-specific digits change the glyphs and advances. The original cluster starts remain 2, 1, 0 in visual order. |
| `AV` in DejaVu Sans | `es` | Substitution used the Spanish language system. Positioning used the Latin default, preserving kerning. |

**Scope matters.** On the [earlier difficult cases](../typography-shaping-cases.json) for the
three overlapping fonts, this raw shaper matched **33 of 56**. This reproduces the earlier
30 of 52 Latin and Greek results plus 3 of 4 Arabic results. The new selection tests answer a
different question. They provide no evidence that the shaping engine has fixed decomposed
accents, default-ignorable characters or stacked marks. NFC, bidi paragraph analysis, fallback
and line layout are deliberately outside this trial. The earlier [differences](../typography-shaping-comparison.md#what-the-working-probe-found)
remain release work.

## The integration boundary

```mermaid
flowchart TD
    A["Caller-supplied static font"] --> B["One owned byte snapshot"]
    B --> C["OpenFontSharp face"]
    B --> D["GSUB, GPOS and GDEF slices"]
    C --> E["Character mapping and horizontal advances"]
    C --> F["Unscaled glyph outlines"]
    D --> G["SharpAstro layout readers"]
    G --> H["Our immutable run plan"]
    I["Script, language, direction and features"] --> H
    H --> J["SharpAstro lookup execution"]
    E --> J
    J --> K["Glyph IDs, clusters, advances and offsets"]
    K --> L["Axiotypic text layout and drawing bridge"]
    F --> L
```

### Read one face

[Hybrid.cs](Hybrid.cs) snapshots the input, checks the static sfnt signature and takes
bounds-checked slices from the table directory. OpenFontSharp loads the same bytes in Unicode
mapping mode with composite point alignment, original data retention disabled and
`FontTableGroups.AdvancedLayout` skipped. The layout reader gets GSUB, GPOS and GDEF directly
from the snapshot. This avoids building two sets of layout objects.

The executor needs three things from a reader. It reads raw tables during setup, maps scalars
to font-local glyph IDs and obtains horizontal advance widths for substituted glyphs. The
[mark and cursive code](https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/GposApplier.cs)
also needs those widths while resolving attachment chains. The final advance is the nominal
advance of the substituted glyph plus the shaped delta, applied once. OpenFontSharp retains
the outline for the same glyph ID. The trial checks positioning. Outline comparisons are in
the [font-reader study](../typography-evaluation.md#reading-fonts-and-outlines).

A good upstream abstraction would express this contract in the core shaping assembly.

```csharp
internal interface IShapingFace
{
    bool TryGetTable(OpenTypeTag tag, out ReadOnlyMemory<byte> data);
    uint MapScalar(Rune scalar);
    int GetHorizontalAdvance(uint glyphId);
}
```

An implementation must own the table memory for the full face lifetime. Add variation-selector
mapping explicitly before supporting those sequences. A production face also needs limits on
input bytes, table count, decompressed size if later admitted, glyph expansion and total work.
Only trusted pinned fonts are appropriate inputs to this probe.

### Keep the execution code and replace planning

| Component | Experiment | Maintainable release target |
| --- | --- | --- |
| Tags, binary reader, buffer, script shapers, lookup parsers, iterators and execution | Compile 20 shared files and, in the original control only, seven Unicode 17 support files. | Use an internalized shaping core with a small reader contract. |
| `LayoutTable` | One declaration in the temporary copy becomes `partial`. [Planning.cs](Planning.cs) can then visit the named systems already in the parsed table. | Add an internal language-aware enumeration method upstream. Avoid depending on private fields. |
| `ShapingFont` and `ShapePlan` | Omit both upstream files. Supply compatible types that bind immutable settings and lookup lists to shared parsed tables. | Pass a plan explicitly to run execution. Keep caches bounded at the face level. |
| Horizontal metrics | A small `HmtxTable` compatibility type delegates to OpenFontSharp. | Use the face contract directly in the executor. |
| Bidi and script itemizers, rendering and codecs | Omit them. The caller supplies an itemized run. | Keep paragraph analysis and Unicode policy in Typography and all rendering in Drawing. |

The trial reuses upstream type names inside an isolated executable to keep the executor
unchanged. A distributed implementation should make these types internal and isolate their
namespace. Avoid exposed duplicate types if an application also references SharpAstro.
The compatibility layer is unnecessary once the upstream contracts exist.

## Selecting a language and features

**Choose a language system per table.** OpenType's [language system tags](https://learn.microsoft.com/en-us/typography/opentype/spec/languagetags)
are four bytes. Application languages use [BCP 47](https://www.rfc-editor.org/rfc/rfc5646).
Serbian `sr-Cyrl` selects script `cyrl` with language `SRB` padded to four bytes with a trailing space.
The caller in this experiment supplies the script separately. A language tag alone cannot
determine the script of mixed text.

1. Start with a logical run of one face, script, direction, style and language. Resolve
   language aliases and script-sensitive language candidates. The trial maps only `und`,
   `sr`, `sr-Cyrl`, `mk`, `ro`, `ur`, `tr` and `es`. Reject unmapped languages in this trial.
2. For each of GSUB and GPOS select the script record. Use the `DFLT` script only if the
   requested script is absent. Try the requested language system under that script, then
   the script's default LangSys. A missing default leaves no features from that table.
   The default is an offset in the script record. Never send `DFLT` as a language tag.
3. Use only the selected language system's features, including its required feature.
   A union with the default system could run incompatible substitutions. Record the actual
   selections independently so callers can distinguish an explicit match from a fallback.
4. Include `locl` by default when the selected system offers it. A named language can also
   change other features, including composition or positioning. Enabling `locl` without
   selecting that language's feature records would miss these differences.

For production use a versioned BCP 47 mapping with tests covering aliases, script and region
distinctions such as simplified and traditional Chinese, and an explicit OpenType-tag override
for specialist applications. Preserve the requested language when falling back to another face.
Offer strict matching as an option. Passing a culture to a number formatter remains the caller's
responsibility.

**Compile one plan per effective configuration.** Start from the default or Arabic shaping
policy, add localized forms, then apply the caller's overrides. Retain all required lookups.
For the [OpenType lookup order](https://learn.microsoft.com/en-us/typography/opentype/spec/chapter2),
sort by lookup index within each stage, combine masks for shared lookups and execute them
once per stage. Keep GSUB and GPOS separate. Preserve the Arabic shaper's per-glyph masks for
isolated, initial, medial and final forms. An ordinary user-facing switch must never activate
all four forms across the run.

The experiment supports run-wide `0` and `1` on a small allowlist. It rejects conflicting
settings such as `pnum=1` with `tnum=1`, unknown tags, other numeric values and explicit
requests absent from the selected systems. Identical duplicate settings collapse to one.
Omitting a setting preserves the shaper default. A font can accept a feature without changing
the chosen text, as Noto Sans demonstrates with `tnum`.

The cache is per face. It keys on script, direction, mapped language and a sorted immutable
representation of the overrides. The probe retains at most 64 plans per face, compiling
additional configurations without caching. A fresh buffer per invocation prevents state
leaking between simultaneous labels. In production benchmark pooled scratch buffers,
use a compact structural key and include policy version and variation coordinates when
applicable. Keep text, em size and display DPI out of static, unhinted design-space plans.

### Calling the prototype

The current probe accepts feature strings so the cases are easy to compare with HarfBuzz.
These calls use the [compiled C# adapter](Hybrid.cs) and the same contract from F#.

```csharp
var face = new HybridTrial.Face(File.ReadAllBytes("Inter-Regular.ttf"));
var ticks = face.Shape("−12.5 °C", "latn", "und", false, "tnum=1");
int advance = ticks.Glyphs.Sum(g => g.Advance);
```

```fsharp
let face = HybridTrial.Face(File.ReadAllBytes("NotoSans-Regular.ttf"))
let label = face.Shape("б", "cyrl", "sr", false, [||])
let glyph = label.Glyphs[0].Id  // 2090u
```

For the [public API](../typography.md#public-values) put language and immutable feature
settings on `TextStyle`. Use a four-byte validated `OpenTypeTag` value and typed choices
for figure spacing, figure style, ligatures and kerning. Provide array-based factories for
F# and ordinary C# calls. Retain distinct default, enabled and disabled states. Use named
direction values. Return unsupported features, selected fallback systems and missing glyphs
as structured diagnostics. The fixture string syntax and exception policy are internal.

### Where more engine work is required

* **Alternates and feature ranges.** [GSUB alternate selection](https://learn.microsoft.com/en-us/typography/opentype/spec/gsub)
  needs an actual alternate index. The [current executor](https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/GsubApplier.cs)
  takes the first entry. A boolean mask cannot implement `salt=2`. For ranges, map original
  UTF-16 spans to clusters, carry values through ligature and expansion operations and
  specify how lookups crossing a range boundary behave. Splitting text at every override
  can break joining, ligatures and kerning.
* **Script coverage.** A LangSys selects font data. It cannot supply missing syllable formation,
  feature stages or reordering. Keep Indic support out of the initial claims. The original
  helpers use Unicode 17 data. The [Unicode 18 variant](Unicode18.cs) delegates mirroring,
  combining class and joining to Meziantou. The replay also switches mark classification.
* **Maintenance.** Maintain a pinned subset with upstream provenance, license notices, a
  reviewed change set and differential tests on every update. Preserve the upstream MIT
  notice and review [OpenFontSharp's imported-code notices](https://github.com/SmithSoft-Studios/OpenFontSharp/blob/4f4cc6a48b0c32cb251794776ad27bec01b57030/LICENSE.md)
  and generated Unicode data notices. Keep the public solution independent of downloaded
  source trees.
* **Release checks.** Expand tests to language systems without defaults, required feature
  conflicts, alternate language candidates, mark attachment, absent glyphs and fallback
  across fonts. Add text-to-outline tests for both exporters, cold concurrent access,
  memory limits, Linux and Arm64, trimming and Native AOT. Recheck dependencies and the
  actual execution path. The assembly list alone cannot certify every code path.

## Replaying locally

The [script](Replay.ps1) requires PowerShell 7.4 or later and the repository SDK. It reads
local files, checks the selected source and binary hashes, builds an isolated client under
`obj/typography-evaluation/feature-replay` and runs the C# and F# checks. No source archive,
font, package or generated binary is tracked. There is no build or test dependency on this
experiment.

Use `obj/typography-evaluation` as the input root, or supply another root with `-Inputs`.
The input layout is as follows.

| Relative path | Input |
| --- | --- |
| `inspect/Fonts.Lib/src` and `inspect/Fonts.Lib/LICENSE` | The `src` folder and license from the [exact upstream source archive](https://github.com/SharpAstro/Fonts.Lib/archive/65775137a7d716babd806a7e3e2272225644741b.zip). Preserve the archive's line endings. |
| `lib/OpenFontSharp.dll` | Extract `lib/net10.0/OpenFontSharp.dll` from the [public package](https://www.nuget.org/packages/OpenFontSharp/1.5.1). |
| `lib/Meziantou.Framework.Unicode.dll` | Only for `-Unicode18`. Extract the `net11.0` assembly from [2.0.19](https://www.nuget.org/packages/Meziantou.Framework.Unicode/2.0.19). |
| `data` | `NotoSans-Regular.ttf`, `NotoSansArabic-Regular.ttf` and `DejaVuSans.ttf` from the [earlier inputs](../typography-evaluation.md#replaying-the-comparison), plus `extras/ttf/Inter-Regular.ttf` from [Inter 4.1](https://github.com/rsms/inter/releases/tag/v4.1). Put the four files directly in `data`. |

```powershell
pwsh -File docs/typography-hybrid/Replay.ps1
pwsh -File docs/typography-hybrid/Replay.ps1 -Unicode18
```

Both invocations gave the same counts on Windows x64 and, on 22 December 2026, on Linux x64 with
PowerShell 7.7.1 and SDK 11.0.101. The second invocation uses a separate `feature-replay-unicode18` output folder. In addition
to the raw comparison it reports an NFC experiment and groups the remaining differences.
See the [results and limits](../typography-shaping-work.md#baseline).

The [50 vectors](cases.json) record exact face hashes. They were generated separately using
HarfBuzz 15.0.0 via [harfbuzzjs](https://github.com/harfbuzz/harfbuzzjs) 1.6.4. Check or
regenerate them with the [locked generator](../typography-shaping-work.md#the-reference-generator). Each run used
the recorded text as UTF-16, an explicit script and direction, the requested language and
only the listed feature overrides. The managed replay reads the expected values directly.
Changing an expectation requires reviewing the source text, font version, language, features
and reference engine together.
