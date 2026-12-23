# Should Axiotypic adopt Skia for text?

**Decision, reconsidered in December 2026.** Stay with [managed typography](typography-production-plan.md)
and [managed drawing](drawing.md), including bitmap rendering. The reconsideration added the
[browser measurements](#in-the-browser), a plain account of [what native code would win](#what-the-evidence-supports)
and three [checkpoints](drawing-typography-plan.md#when-to-reconsider-native-libraries) that
reopen the question on evidence.
The [experiments](typography-skia/Replay.ps1) remain optional references outside the solution.

## The choices

| Configuration | Work it takes off our hands | Cost or limitation | When to choose it |
| --- | --- | --- | --- |
| Our own reader, adapted SharpAstro and managed Drawing | Most low-level lookup execution | Maintain a [font reader](typography-shaping-comparison.md#result-of-the-reader-trial) and 20 forked files, a feature planner, script logic, tricky mark and control handling, plus our rasterizer | An all-managed library is a product requirement and the first release can describe a limited repertoire |
| HarfBuzzSharp, OpenFontSharp and managed Drawing | Script-specific shaping, substitution, positioning and OpenType lookup scheduling | One native library, two font readers and an additional font copy in this trial. Our raster work remains | Broader script support is urgent and a native dependency is acceptable |
| Managed Typography and a SkiaSharp renderer | Path rasterization, antialiasing, clipping, blending, image encoding and optionally direct glyph painting | Same shaping work as today. A native rendering package and another set of output tests | A host already uses Skia or the cost of a production rasterizer dominates |
| HarfBuzzSharp and SkiaSharp under our layout API | Run shaping, font paths, glyph rasterization, graphics and image encoding. Could retire both the adapted source and OpenFontSharp for supported faces | Two native libraries, platform testing and approval of Skia's outline, metric and font format behavior | Native deployment is routine and shipping a broad drawing and text stack quickly matters most |

If a checkpoint fires, take the rows in this order. HarfBuzzSharp behind the single-run adapter
comes first, since shaping is where the managed stack is weakest. A Skia renderer comes second
and as an optional package, so that only the applications that reference it carry it. The last
row, with Skia required everywhere, is the least code and the largest footprint for every user.

A report that only measures columns should never have to load a canvas. A plot that renders
a million points may benefit from a different rasterizer even if it has only ten labels.
Changing the shaper has little bearing on the size of that SVG. Keep [selective rasterization](plotting-rendering.md)
so dense marks can become one image while axes and text stay vector.

## What the .NET bindings actually do

The experiment used [SkiaSharp 4.159.0](https://www.nuget.org/packages/SkiaSharp/4.159.0),
[SkiaSharp.HarfBuzz 4.159.0](https://www.nuget.org/packages/SkiaSharp.HarfBuzz/4.159.0)
and [HarfBuzzSharp 15.0.0.100](https://www.nuget.org/packages/HarfBuzzSharp/15.0.0.100).
The [release notes](https://dotnet.github.io/SkiaSharp/docs/releases/4.159.0.html)
identify Skia m159 and HarfBuzz 15.0.0. These are separable packages.

* **SkiaSharp** exposes [font and path operations](https://api.skia.org/classSkFont.html)
  and a [canvas](https://api.skia.org/classSkCanvas.html). In Noto Sans, `SKFont.GetGlyphs`
  returned six IDs for `office`. Default shaping produced four, including an `ffi` ligature.
  Mapping Arabic `سلام` returned four nominal glyphs, while shaping produced three joined
  glyphs in visual order. Measuring nominal glyphs can change chart layout.
* **SkiaSharp.HarfBuzz** supplies `SKShaper`. Its buffer overload respects an explicit
  language. For Serbian `б` it selected glyph 2090, where the string overload returned 457
  on this host. For `سلام` the string overload reported cluster starts `6, 2, 0`. Passing a
  UTF-16 buffer gave the required `3, 1, 0`. The public `Shape` overloads inspected accept
  no feature list. The result carries points and an overall width. Recovering exact integer
  advances and mark offsets from those points would be lossy.
* **HarfBuzzSharp** accepts text, direction, script, language and
  [feature values](https://harfbuzz.github.io/shaping-opentype-features.html). With
  `Buffer.AddUtf16`, OpenType font functions and both scales set to units per em, we got
  the original UTF-16 starts, IDs, advances and offsets directly. In Inter, `tnum=1` gave
  ten advances of 1,328. This is the useful entry point for our scientific labels.
* **Paragraph layout** is another decision. Upstream C++ [SkParagraph](https://skia.googlesource.com/skia/+/refs/heads/main/modules/skparagraph/include/Paragraph.h)
  has line layout and painting. We found no equivalent public paragraph API in the three
  assemblies tested. Adopting it through another binding would require its own evaluation
  of source ranges, font resolution, headless measurement and export.

## How much shaping work would disappear?

The [probe](typography-skia/Probe.cs) validates font hashes and compares every glyph ID,
UTF-16 start, horizontal advance and both offsets, in order, using the same static faces.

| Suite | Managed prototype | Direct HarfBuzzSharp |
| --- | ---: | ---: |
| [Feature and language selection](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/feature-cases.json), four faces | 50/50 | 50/50 |
| [Difficult runs](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shaping-cases.json), three overlapping faces, unmodified input | 33/56 | 56/56 |
| Same 56 after experimental per-grapheme NFC and source remapping | 45/56 | Already matched on original text |

The suites overlap. The native probe also matched the four earlier switches and two examples
each for Hebrew and Devanagari. The reference files were generated with the same HarfBuzz
15.0.0 through WebAssembly. This establishes binding and configuration parity. These samples
cannot establish independent typographic correctness or qualify a whole writing system.

HarfBuzz matched all eleven [remaining cases](typography-shaping-work.md#case-register)
after the managed normalization experiment, including join controls, variation selectors,
zero-width spaces, soft hyphens and an Arabic mark stack. It removes substantial work inside
a run. For example, it handles the unbroken soft hyphen. **We still have to choose a break,
show the right hyphen and reshape the affected line ends.**

The probe also drew each result with `SKTextBlobBuilder.AddPositionedRun` at 48 pixels per em
on a transparent CPU bitmap. Every run produced ink. This checks the handoff and coordinate
conversion only. Compare curves, bounds, clipping, small-size legibility and rendered
images separately before replacing the [managed drawing path](drawing.md).

## What users would ship

These are four [small Release clients](typography-skia/Client.cs) published with SDK 11.0.101
and runtime 11.0.1, self-contained `win-x64`, full trimming. Totals exclude PDBs and the
input fonts. All enumerate graphemes using Meziantou.Framework.Unicode 2.0.19. The three
text clients also shape, print glyph tuples and read outline point counts. They use either
OpenFontSharp 1.5.1 or `SKFont.GetGlyphPath`. The native clients call HarfBuzzSharp directly.
No renderer, chart code or GPU workload was included in this size comparison.

| Client | Published bytes | Total MiB | Added over baseline |
| --- | ---: | ---: | ---: |
| Font bytes and grapheme enumeration | 21,843,348 | 20.83 | — |
| Current Unicode 18 hybrid | 23,022,867 | 21.96 | 1.12 MiB |
| HarfBuzzSharp and OpenFontSharp | 25,622,126 | 24.44 | 3.60 MiB |
| HarfBuzzSharp and SkiaSharp | 37,920,369 | 36.16 | 15.33 MiB |

Relative to the hybrid the increases were **2.48 MiB** and **14.21 MiB**. The
[earlier comparison](typography-shaping-comparison.md#what-ships-in-a-text-client) used
different clients. Compare rows within each experiment. An application already shipping
Skia may pay much less for reuse. The cost of our eventual managed rasterizer is unknown.

Uncompressed native files in the NuGet runtime folders give a separate view of the deployment
cost. These numbers exclude managed wrappers and symbols. Only Windows x64 was executed.

| Runtime asset | HarfBuzzSharp | SkiaSharp |
| --- | ---: | ---: |
| Windows x64 | 2.52 MiB | 12.66 MiB |
| Windows Arm64 | 2.73 MiB | 10.82 MiB |
| Linux x64 | 3.71 MiB | 11.91 MiB |
| Linux Arm64 | 3.62 MiB | 11.80 MiB |
| macOS `osx` | 3.59 MiB | 15.39 MiB |

The [package guide](https://github.com/dotnet/SkiaSharp/blob/main/documentation/dev/packages.md)
covers runtime-specific assets. Even [Linux.NoDependencies](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Linux.NoDependencies/4.159.0)
contains a native `libSkiaSharp.so`, 11.87 MiB for Linux x64. Budget for compatible binaries,
native loading, upstream fixes, bundled component notices and tests for each advertised target.
Test single-file, trimming and Native AOT independently before promising support.

### In the browser

Both libraries publish WebAssembly assets as Emscripten static libraries, for single- and
multi-threaded builds with and without SIMD. [SkiaSharp.NativeAssets.WebAssembly 4.159.0](https://www.nuget.org/packages/SkiaSharp.NativeAssets.WebAssembly/4.159.0)
and [HarfBuzzSharp.NativeAssets.WebAssembly 15.0.0.100](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.WebAssembly/15.0.0.100)
each carry a build for Emscripten 6.0.2, the version the .NET 11 workload uses. A consuming
application must install the `wasm-tools` workload and relink the runtime with them.

The [browser probe](typography-skia/Browser.cs) is one client compiled five ways by a
[script](typography-skia/Browser.ps1). Every variant fetches the same font and compresses a
buffer with the framework's `ZLibStream`. The download is the published `_framework` folder,
trimmed, Release, SDK 11.0.101.

| Client | Bytes | Brotli bytes | Added bytes | Added Brotli bytes |
| --- | ---: | ---: | ---: | ---: |
| Framework only, relinked | 3,630,521 | 1,097,736 | — | — |
| Managed reader and Unicode data, relinked | 4,705,390 | 1,401,826 | 1,074,869 | 304,090 |
| HarfBuzzSharp | 4,734,330 | 1,334,808 | 1,103,809 | 237,072 |
| HarfBuzzSharp and SkiaSharp | 8,356,605 | 2,341,491 | 4,726,084 | 1,243,755 |
| Managed reader and Unicode data, stock runtime | 6,897,142 | 2,098,205 | | |

* **Both native libraries work.** The last native client linked and ran in a browser. It shaped
  `office −12.5 °C` to 15 glyphs, drew a line, a disc and text on a CPU surface and encoded a
  3,927-byte PNG. WebAssembly is a supported target for them, with no reason to rule them out.
* **The managed row is a lower bound.** It has OpenFontSharp and Meziantou with no shaper, and
  is already a larger compressed download than HarfBuzz. Of the 1,074,869 bytes it adds, 243,993 are
  OpenFontSharp and 695,065 are the framework code-page tables that OpenFontSharp needs.
  [Our own reader](typography-shaping-comparison.md#result-of-the-reader-trial) needs neither and added
  13,312 bytes to a trimmed desktop client. Measure this row again with it. The HarfBuzz row in turn has
  no outline reader and no Unicode segmentation. Neither row is a complete text stack.
* **The relink is the real difference.** The first four rows were published on a machine with
  the workload, which relinks and drops the globalization data. The stock row is what an
  application without the workload ships. It counts one of the three ICU data files, the one
  for western European locales. A managed library leaves that choice with the application. A
  native one takes it away, and ties each .NET release to a matching native build.
* **Speed is unmeasured.** Managed code runs in the interpreter unless the application
  compiles ahead of time, which also needs the workload. Skia and HarfBuzz arrive compiled. Time
  a managed rasterizer in the interpreter before promising bitmaps in the browser. An SVG needs
  no rasterizer there, since the browser draws it.

On Linux, neither main package carries a native file. An application adds
`HarfBuzzSharp.NativeAssets.Linux` and either `SkiaSharp.NativeAssets.Linux`, which needs
fontconfig, or the build with no dependencies. A library that wanted this to work unaided would
reference those packages for every consumer.

### Short-label timings

One [local measurement](typography-skia/Timing.cs) on Windows x64 used eight short Noto Sans
labels, including `−12.5 °C`, `office` and `Time (ms)`. All three paths returned equal owned
glyph arrays. After three warmup rounds, the test rotated execution order and took the median
of 15 batches of 20,000 runs per method with tiered compilation disabled.

| Warm path | Microseconds per label | Managed bytes per label |
| --- | ---: | ---: |
| Managed prototype, cached plans | 0.80 | 2,438 |
| Direct HarfBuzzSharp, fresh buffer | 0.97 | 150 |
| Direct HarfBuzzSharp, reset buffer | 0.79 | 118 |

The small timing differences varied across runs. The allocation difference deserves attention.
The hybrid validates options and creates scratch state per call. The native adapter preselects
the script and language, reads spans and omits our strict validation. Managed allocation
counters exclude native memory. This measures warm adapters only. Loading, fallback, complete
layout, rasterization, throughput under contention and peak memory require separate tests.
Optimize scratch storage and empty feature requests before drawing conclusions about speed.

## Work that stays with us

1. **Keep the C# and F# contracts.** Accept supplied faces and typed features. Return
   immutable glyph runs, baselines, source spans, ink and advances without exposing provider
   handles. Keep the internal boundary at a resolved, single-face logical run. Keep lookup
   stages inside the managed executor so a native adapter never applies a second feature plan.
2. **Own text policy.** Retain Unicode analysis, bidirectional levels, itemization, fallback,
   break selection and line assembly. [HarfBuzz shapes one run at a time](https://harfbuzz.github.io/what-harfbuzz-doesnt-do.html).
   Its [clusters](https://harfbuzz.github.io/clusters.html) alone cannot supply all source
   ranges or caret stops. Preserve joining context at boundaries and avoid reversing RTL
   glyphs twice. Qualify the shaper's [Unicode functions](https://harfbuzz.github.io/harfbuzz-hb-unicode.html)
   alongside the managed Unicode data. A native switch changes the single-provider assumption.
3. **Define what we promise about features.** Retain conflict checks and diagnostics. A
   successful native shape cannot tell us that every requested feature exists or which
   GSUB and GPOS language systems were chosen. Keep a small table inspector if we promise
   strict availability or an explicit OpenType language-system override. Test the existing
   nine rejections separately. Matching enabled features does not establish rejection parity.
4. **Control lifetime and identity.** Use identical bytes, face index, units and eventually
   axis coordinates for shaping and drawing. One stream-based trial lost the `ffi` ligature
   on a repeated request. File-backed input and an [explicit copy](typography-skia/FontBytes.cs)
   passed. The cause is unresolved. The replay uses [duplicate mode](https://harfbuzz.github.io/harfbuzz-hb-blob.html)
   and releases the pin immediately. Bound cached bytes, dispose native resources, isolate
   scratch buffers and test eviction, GC and concurrent use before shipping.
5. **Share one layout.** Keep advances in design units until conversion to logical coordinates.
   Reuse positions across SVG, bitmap and WinUI. A Skia renderer can consume recorded paths
   without loading fonts, or use the exact face and positioned IDs for native text. Test both
   at small sizes. Keep the SVG writer for reusable definitions and accessible label metadata.

## What the evidence supports

Native code would win three things. It matches 56 of 56 difficult runs today against 33. It
replaces a forked shaper and a rasterizer that we would otherwise write and keep. Its upstream
is an established repository with many contributors, where we would own a font reader and a fork of a
young single-maintainer project. Its costs are native files for every platform and consumer, a second
Linux package, and a workload and relink for every browser application. The plans stay managed because the
product requirement is that nothing beyond the shared framework ships. That choice is recorded
with [its accepted costs](drawing-typography-plan.md#reconsidered-in-december-2026).

* **Shaping.** The differences give us [specific managed fixes to test](typography-shaping-work.md).
  The prototype still has room to reduce scratch allocations. If a required script remains
  impractical to support, compare direct HarfBuzzSharp with the managed shaper using the
  same outlines and layout.
* **Rendering.** Drawing ink in a smoke test tells us little about rendering a complete
  chart. Establish a managed baseline for a small chart, a dense scatter plot and a
  mixed-direction report. If the renderer misses a quality or performance target, replay
  the same picture in SkiaSharp and compare output, time and memory with text layout fixed.

## Replay

Use PowerShell 7.4 or later on Windows x64 and the repository SDK. Prepare the
[Unicode 18 hybrid inputs](typography-hybrid/README.md#replaying-locally) and add
`NotoSansHebrew-Regular.ttf` and `NotoSansDevanagari-Regular.ttf` from the
[earlier font set](typography-evaluation.md#replaying-the-comparison) to `data`.
The script first checks the managed baseline. It restores pinned research dependencies
from public NuGet by default. Pass `-Sources` for local package directories. Only the packages
that the scripts name are pinned. There is no lock file, so the versions and hashes of transitive
packages are not checked.

```powershell
pwsh -File docs/typography-skia/Replay.ps1
pwsh -File docs/typography-skia/Replay.ps1 -Publish
```

The second invocation also builds and runs all four trimmed clients. Generated files live
under `obj/typography-evaluation`. The repository build and tests run independently of this
experiment.

The browser probe needs the `wasm-tools` workload and no local inputs. Pass any TrueType file
to copy beside each client, then serve one `publish/wwwroot` folder over HTTP and open it.

```powershell
pwsh -File docs/typography-skia/Browser.ps1 -Font path/to/font.ttf
```
