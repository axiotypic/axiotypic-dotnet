# Managed drawing and typography for .NET

**Direction.** Build typography, drawing and plotting as fully managed .NET. This was
[reconsidered in December 2026](#reconsidered-in-december-2026) against HarfBuzz and Skia, with browser
WebAssembly in scope, and kept. The plan and its component choices were accepted on 22 December 2026. The
[implementation plan](plotting-implementation-plan.md) lists the pull requests. **Typography** turns text and supplied
fonts into measured, positioned glyphs. **Drawing** turns geometry into a reusable picture, SVG or pixels. A small
bridge records a laid-out line of text in a picture. [Plot](plotting-plan.md) is the first consumer. Neither family
knows about charts, statistics, controls or windows.

Build the public .NET contracts, geometry, recording, layout policy and renderers here.
The [typography production plan](typography-production-plan.md) uses [our own font
reader](typography-shaping-comparison.md#result-of-the-reader-trial), a one-time fork of a SharpAstro
source subset for shaping and Meziantou for Unicode.
The [evaluation](typography-evaluation.md) and [deployment comparison](typography-shaping-comparison.md)
explain the trade-offs. The [hybrid prototype](typography-hybrid/README.md) verifies run-wide
feature controls and named language systems without graphics packages.

| Read next | Design question |
| --- | --- |
| [Drawing](drawing.md) | What does a recorded picture contain, and how can SVG and PNG agree? |
| [Typography](typography.md) | How do font data, Unicode, shaping and line layout become reusable text? |
| [Skia and HarfBuzz review](typography-skia-review.md) | What would we gain and ship if we allowed native shaping or rendering, on the desktop and in the browser? |
| [Reuse decisions](#reuse-decisions) | Which existing components merit an integration trial? |
| [Parallel work](#parallel-work) | What can start before the other family is ready? |
| [Plot integration](plotting-rendering.md#managed-drawing) | Where do numerical transforms end and drawing coordinates begin? |

## The dependency boundary

An arrow means the package on the left references the one on the right.

```mermaid
flowchart LR
    P["Plot"] --> N["Statistics, DataFrames and Numerics"]
    P --> B["Drawing.Text"]
    B --> T["Typography"]
    B --> D["Drawing"]
    P --> F["Typography.Fonts.DejaVuSans"]
    F --> T
    P --> M["Typography.Fonts.NotoSansMath"]
    M --> T
    R["Drawing.Raster"] --> D
    App["Report or Windows app"] --> P
    App --> R
```

| Proposed package | Public responsibility | Can be used on its own for |
| --- | --- | --- |
| `Axiotypic.Typography` | Faces from supplied bytes, fallback, shaping, text metrics, line layout, glyph outlines and source ranges | Measuring a report column or returning positioned glyphs to another renderer |
| `Axiotypic.Typography.Fonts.DejaVuSans` | One embedded [default face](typography.md#a-default-face) with its license | A label or figure when the caller has no font to supply |
| `Axiotypic.Typography.Fonts.NotoSansMath` | One embedded [mathematical face](typography.md#a-default-face) with its license | Symbols that the first font of a label lacks |
| `Axiotypic.Drawing` | Geometry, transforms, paths, paint, clips, picture builder, frozen pictures and SVG writing | A diagram or icon with no text engine or image codec |
| `Axiotypic.Drawing.Text` | Record a Typography layout into a picture, preserving text and reusable glyph geometry | A labeled diagram exported to SVG |
| `Axiotypic.Drawing.Raster` | CPU coverage, compositing, owned or borrowed pixel buffers and PNG writing. Second increment | A headless thumbnail, with no font dependency for a pre-recorded picture |

The `drawing/` family contains Drawing and Drawing.Text. Drawing.Raster belongs to the bitmap increment. The font
packages live in `typography/`. The packages share [one version](versioning.md#one-version). Keep SVG in the core
while it needs only framework APIs. The text bridge uses the public Typography API to get glyph contours in font units.
It caches one path per face and glyph ID across pictures. Keep command storage internal to the Drawing assemblies.
Consider a public renderer interface once another renderer shows which operations it needs.

This costs one small bridge but avoids a cycle and keeps a font parser out of geometry-only apps.
A single Drawing → Typography reference would be simpler if all callers needed text. Test a text-free
icon app and a measure-only app on every release to preserve the separation.

**Fully managed** means our packages and their package dependencies add only managed assemblies and data to an
application. Nothing beyond the .NET shared framework ships or needs installing. No package-supplied native binaries,
platform font discovery, P/Invoke in our assemblies or their package dependencies, browser or helper process.

The rule does not preclude the native components inside the .NET runtime. Framework APIs may call them, as `ZLibStream`
calls the runtime's own zlib. They arrive with the runtime on every platform it supports, so they add no deployment
step. Use them where they fit. Memory allocation and JIT-generated SIMD are the same kind of service. A consuming app
can use WinUI, with all Windows types and lifetime management on its side.

## Reconsidered in December 2026

The question was whether a maintained native library, SkiaSharp with HarfBuzzSharp, should supply
cross-platform shaping and rendering in place of code we would own. The
[review](typography-skia-review.md) holds the measurements. This is what they showed.

| | Fully managed, as proposed | HarfBuzzSharp for shaping | SkiaSharp for drawing as well |
| --- | --- | --- | --- |
| Difficult shaping runs matched | 33 of 56 today, with 23 [cases to close](typography-shaping-work.md#case-register) | 56 of 56 | 56 of 56 |
| Code we own | A font reader, a forked shaper, a rasterizer, strokes, compositing and PNG framing | The font reader, the rasterizer and PNG framing | Adapters and the SVG writer |
| Upstream | One young single-maintainer project, forked once, and one established one | The HarfBuzz binding in the `dotnet/SkiaSharp` repository | The Skia binding in the same repository |
| Native files per desktop platform | None | 2.5 to 3.7 MiB | A further 10.8 to 15.4 MiB |
| Browser download, Brotli, over a bare client | 0.30 MB for OpenFontSharp and Unicode data, before the shaper. Not measured with our own reader | 0.24 MB | 1.24 MB with HarfBuzz |
| Browser build | Ordinary IL. No workload | Every consuming app installs `wasm-tools` and relinks | The same |
| Linux | Nothing to add | The main package covers Windows and macOS. Linux needs a further native package | The same, with a choice between a fontconfig build and one with no dependencies |
| Rendering speed | Unmeasured. Interpreted in the browser unless the app compiles ahead of time | Unmeasured for our rasterizer | Compiled Skia |

The native route wins on script coverage, on the amount of code to own and on upstream health. In
the browser its shaper was a smaller download than OpenFontSharp and Unicode data alone, though
[our own reader](typography-skia-review.md#in-the-browser) removes most of those bytes. Both libraries linked against
the Emscripten version that .NET 11 uses and ran in a browser, so WebAssembly is no barrier to them.

The decision is to stay fully managed all the same, for three reasons.

1. **Every consumer would pay.** A measure-only report and an SVG-only chart would carry native files for each platform
   they publish to. Splitting the native part into optional packages narrows this to the applications that reference
   them, at the price of a second implementation to keep in step.
2. **The browser cost is a build requirement.** The native assets are static libraries. An
   application must install a workload and relink the runtime to use them, and each .NET release
   with a new Emscripten needs a matching native release. Managed assemblies load as they are.
3. **Nothing beyond the shared framework is the product requirement.** It is what lets one package
   run unchanged wherever .NET runs.

These are the costs accepted with that choice. Record them and do not let them drift.

* The first preview [qualifies a narrow repertoire](typography.md#what-the-first-preview-qualifies)
  and declines the rest with a diagnostic.
* The font reader, the text engine around the forked shaper and the rasterizer are ours to build and
  maintain. The estimates are 2 to 3, 7 to 14 and 4 to 8 engineer-weeks before any upkeep.
* Managed rasterizing in the browser interpreter has not been timed. Time it before promising
  bitmap output there. SVG needs no rasterizer, and a browser draws it natively.

## When to reconsider native libraries

Keep one managed implementation of each operation. The [Skia and HarfBuzz experiment](typography-skia-review.md) is
optional research, separate from the solution, normal tests and shipping packages. Keep provider types out of the C# and
F# APIs. There is no need for a backend selector or a native fallback.

Three checkpoints reopen the question on evidence. Give each an owner and a date when its work is scheduled.

| Checkpoint | Reopen when | First alternative to test |
| --- | --- | --- |
| End of shaper qualification | A case in a script the preview must support stays open, or the text line has taken more than its upper estimate of 14 engineer-weeks | HarfBuzzSharp behind the existing single-run adapter, with the reader and layout unchanged |
| First dense plot on the managed rasterizer | It misses the render-time budget set from the benchmark, on the desktop or in the browser interpreter | An optional `Axiotypic.Drawing.Skia` package that replays the same picture. Drawing and SVG stay as they are |
| An upstream pin older than twelve months with fixes we need | We have become the only maintainer of code we did not write | Replace the pinned component, or use the native shaper |

[Our own font reader](typography-shaping-comparison.md#result-of-the-reader-trial) adds 2 to 3 weeks,
so the limit in the first row is 16 to 17 engineer-weeks.

Outside those checkpoints, reopen the decision for an individual component only when a real
requirement is at risk. In either case, gather this evidence before changing the decision.

1. Capture a reproducible case and its acceptance criterion, such as correct mark placement
   for a required script or a render-time budget for a dense plot on target hardware.
2. Test the managed implementation, identify the cause and assess a focused managed fix.
   Record the remaining gap or why the fix is impractical.
3. Demonstrate that the proposed library meets the same criterion on the same inputs.
   Weigh the gain against deployment size, platform coverage and ongoing maintenance.

Evaluate shaping and rasterization independently. A failing text case can justify revisiting
the shaper without changing the renderer. Keep the managed path while the evidence is incomplete.

The design already keeps a later switch cheap. Provider types sit behind internal adapters. The
recorded glyph runs come from HarfBuzz, so a native shaper adapter would be checked against the
vectors it produced. A picture replays through any renderer that can fill a path.

## Prove reuse with three small clients

1. **Plot first.** Lay out the irregular scatter and the ordered bars from the
   [plotting examples](plotting-plan.md#check-the-inputs-today). Measure labels, choose ticks and project points in
   Plot. Return a `Picture` alongside the chart's own table and transforms. Write that picture as SVG and replay it
   through the raster prototype without preparing another figure.
2. **A report label.** Fit a name and a right-aligned value inside a fixed rectangle, draw a rule
   and an icon, then place the same label at two translations. This tests baseline alignment,
   overhang, repeated glyphs, clips, placement and output scaling without a single axis or data series.
3. **Independent consumers.** A text-only client returns widths and source ranges without referencing
   Drawing. A geometry-only client renders an icon with a hole without loading any font. Inspect the
   packages each consumer actually restores.

### A shared check that runs now

```shell
dotnet fsi --warnaserror+ --exec docs/drawing-typography-reference.fsx
dotnet run --file docs/plotting-bitmap-reference.cs
```

The [F# check](drawing-typography-reference.fsx) uses only the framework. It verifies a synthetic glyph transform and
rotation, Unicode indexing and three compositing results. The [C# bitmap experiment](plotting-bitmap-reference.cs)
uses Numerics for reproducible coordinates and writes PNGs with the framework's zlib stream. These are reference
calculations. Neither implements the proposed libraries.

## Reuse decisions

### Already in the repository or .NET

| Need | Decision |
| --- | --- |
| Scalar, vector and buffer operations | Use `double` for public geometry, `System.Numerics` vectors and matrices where their precision suffices, `Span<T>` for synchronous operations, `Memory<T>` or owned arrays for storage. Use `BinaryPrimitives`, `Rune`, `XmlWriter`, `Stream` and the centrally versioned `System.IO.Hashing`. |
| DEFLATE for PNG | Use the framework's `ZLibStream`. It calls the zlib inside the runtime and is available on every platform .NET supports. The browser probe compressed with it and needed no workload. |
| Growable temporary buffers | Start with framework buffers. Compare [Collections' experimental ArrayBuilder](../collections/src/Axiotypic.Collections/README.md) for path and glyph scratch space. Copy the written prefix before disposal. Keep it internal and adopt only if the allocation benefit justifies the family dependency. |
| Language, culture and content | Accept explicit language and direction. An app can pass [LanguageTag](../globalization/src/Axiotypic.Globalization/README.md) as text. Its 35-character limit and dependency on Values make it a poor mandatory type for a general shaper. Use [Localization](../localization/src/Axiotypic.Localization.Resources/README.md) upstream for translated strings. |
| Data, statistics and units | Leave [DataFrames](../numerics/src/Axiotypic.DataFrames/README.md) series, `DataPoint<T>`, tensor reductions, measurement units and F# measures with the caller. The graphics libraries should accept plain coordinates and text without importing data-frame support. |

### Managed package review

Typography uses Meziantou.Framework.Unicode for Unicode properties. The [typography results](typography-evaluation.md)
include comparisons with other libraries. The drawing and compression entries below are metadata reviews.

| Candidate | What the inspection established | Decision and next test |
| --- | --- | --- |
| [Meziantou.Framework.Unicode 2.0.19](https://www.nuget.org/packages/Meziantou.Framework.Unicode/2.0.19) | Its `net11.0` assembly passed the direct import screen and the tested Unicode 18 cases. The `net10.0` asset declares a native import. | Use the `net11.0` asset behind one adapter. Pin the Unicode version and repeat the checks on upgrades. |
| [Unicode.Bidi 0.4.0](https://www.nuget.org/packages/Unicode.Bidi/0.4.0) | Matched both bidi corpora. | Standalone fallback if the combined Unicode provider fails qualification. |
| [SharpAstro.Fonts.Shaping 3.2.1951](https://www.nuget.org/packages/SharpAstro.Fonts.Shaping/3.2.1951) and [Fonts](https://www.nuget.org/packages/SharpAstro.Fonts/3.2.1951) | The package graph includes six graphics and codec dependencies. | Fork the [20-file source selection](typography-upstream.md) once and own it. Keep the packages for comparison only. |
| [OpenFontSharp 1.5.1](https://www.nuget.org/packages/OpenFontSharp/1.5.1) | In Unicode mode it matched the tested coverage and advances across five static faces. The basic shaper omits cluster information. | [Our own reader](typography-shaping-comparison.md#result-of-the-reader-trial) replaces it. Keep it only to compare results. |
| [SixLabors.Fonts 3.2.1](https://www.nuget.org/packages/SixLabors.Fonts/3.2.1), [ImageSharp.Drawing 3.1.3](https://www.nuget.org/packages/SixLabors.ImageSharp.Drawing/3.1.3) and [DRIT.Drawing 26.11.1964](https://www.nuget.org/packages/DRIT.Drawing/26.11.1964) | Fonts declares imports including DirectWrite, CoreText and fontconfig. ImageSharp.Drawing depends on Fonts. DRIT.Drawing also declares platform font imports. | Exclude these versions under the managed-only rule. Study [glyph rendering callbacks](https://docs.sixlabors.com/articles/fonts/customrendering.html) as an API reference. |
| [Clipper2 1.5.4](https://www.nuget.org/packages/Clipper2/1.5.4) | The netstandard2.0 asset had no direct imports or dependencies. Its [polygon operations](https://angusj.com/clipper2/Docs/Overview.htm) include clipping and offsets with integer precision limits. | Build the simple rectangle clip. Trial Clipper2 only if consumers need arbitrary polygon booleans. Check quantization, winding, overflow and curve flattening first. |
| [ZLibDotNet 0.1.1](https://www.nuget.org/packages/ZLibDotNet/0.1.1) and [SharpZipLib 1.4.2](https://www.nuget.org/packages/SharpZipLib/1.4.2) | Their respective net7.0 and net6.0 assets had no package dependencies or direct native imports. Their latest releases date from March 2024 and January 2023. | Not needed. The framework compressor is within the rule, is maintained with the runtime and is one fewer dependency. |
| [Sdcb.SimdCodecs.Png 2.1.0](https://www.nuget.org/packages/Sdcb.SimdCodecs.Png/2.1.0) | No direct native import found. Its assembly references framework `ZLibStream` and `DeflateStream`. | Compare a complete PNG writer with our own framing and filters in the bitmap increment. Keep the public drawing API independent of the codec. |

**How to repeat the screen.** Read the corresponding nupkg from NuGet.org as a ZIP. Check the nuspec dependency groups,
license files, build targets, runtime assets and matching `lib/` assemblies. Use `PEReader` and `MetadataReader`
without loading candidate code. Inspect methods marked `PinvokeImpl`, imported module names and type references.
Repeat against the resolved graph for each target, including the package assets selected for a specific platform.
A dependency-free manifest can still contain OS imports. A framework type reference alone cannot establish
whether a particular path is executed.

The .NET 11 compression assembly declares native DEFLATE entry points. They resolve to the zlib that ships inside
the runtime, which the rule allows. The screen is for what a package adds beyond the shared framework. Passing the
import check is only a first step. Before adoption, review source, dynamic loading, license and attribution, package
maintenance and public restore requirements. Publish clean trimmed and AOT clients and inspect their output relative to
the same empty app. A successful metadata screen alone cannot qualify a package.

### What would change the build decision?

Use the same face, text, dimensions, input rows and performance cases for each candidate. Reject any implementation
that fails the managed dependency check, requires secrets to build the public repository, or cannot meet the correctness
cases. Among the remaining options, prefer the one with the smallest maintenance and deployment cost. Record deviations
and measured costs before adoption. Keep external types behind internal adapters.

* For the chosen typography stack, use one face identity for mapping, positioning and ink.
  Review any source or provider change using the [ownership rules](typography-upstream.md#taking-an-upstream-change).
* If no Unicode package qualifies, generate versioned tables from the public Unicode data and
  implement only the algorithms in the supported scope. Ship the generated data and tests with
  Typography. Keep Unicode version changes separate from font changes.
* Own the PNG framing and row filters and compress with the framework's `ZLibStream`. Use a PNG
  package in their place only if it consumes rows with bounded memory, preserves the required
  pixel format, passes the deployment checks and is measurably better.

## Parallel work

| Workstream | First independent work | Integration test |
| --- | --- | --- |
| Drawing model | Record an icon and transformed groups. Define geometry, ownership, clipping and paint order. | Render a frozen subpicture twice after its builder has changed. |
| Text reading | Wrap one static face, enforce input budgets and validate curve flags and composite placement. | Reuse a composite glyph and verify ink bounds and metrics. |
| Unicode | Reproduce the [Unicode 18 results](typography-evaluation.md#unicode-evidence). Preserve logical ranges through normalization and itemization. | Resolve a mixed-direction line and recover original ranges after composition. |
| Shaping | Replay the [recorded runs](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shaping-cases.json). Qualify the reader and shaper together and expose supported capabilities. | Measure, place and inspect a line with combining marks and a fallback face. |
| SVG | Use a fixed path and symbol list. Verify escaping, document units, clipping and IDs. | Emit one report label as exact outlines with its text as the title, then as a text element. |
| Pixels, as a prototype until the bitmap increment | Compare scalar coverage and source-over against tiny reference images. | Render the same picture at 1× and 2× without moving labels. |
| PNG, in the bitmap increment | Supply synthetic rows to the framework zlib stream under each row filter and to an independent decoder. | Decode the raster output byte for byte, including alpha and row padding cases. |
| Text bridge and plotting | Agree glyph coordinates, baseline origin and source ranges. Lay out the two charts using fixed metrics. | Replace fixed metrics with a real face. Check rotation, missing glyphs, source rows and the standalone report label. |

### Integration and release order

1. **Contract review.** Share a synthetic glyph, an icon, a measured string and a two-layer color
   fixture. Compile the C# and F# sketches against draft signatures. Start the [typography
   workstreams](typography-production-plan.md#parallel-delivery).
2. **Independent prototypes.** In parallel, deliver a static-font line with source ranges and a
   geometry-only picture with SVG output. Replay that picture through a raster prototype, so that
   pixels test the recording before its contract is published. Neither library waits for Plot.
3. **First integrated release candidate.** Record the text line in Drawing and use it in the label and both plots.
   Exercise the SVG exporter, the default face, the separate application-side WinUI trial and the standalone clients.
   Defer bitmaps, further scripts, arbitrary path operations and codecs until these contracts work.
4. **Release.** Use [family layout](development.md#layout-of-a-family) for `typography/` and `drawing/`, each
   with its own solution filter, source, `*.Tests` and benchmarks. Add the projects to `Axiotypic.slnx`. Inherit
   `$(LibraryTargetFrameworks)`, the shared version, central package versions, XML docs, AOT checks and warnings as
   errors. Merge Typography first, Drawing next and Plot last. The [publisher](../.github/workflows/publish.yml) packs
   every packable project in the solution, so set `IsPackable` to `false` in each library until it passes its release
   gates. Record its [public API](../CONTRIBUTING.md#public-api-baselines) before it ships.
5. **Bitmap increment.** Release `Axiotypic.Drawing.Raster` with coverage, strokes, compositing, pixel buffers and PNG.
   The [cross-family order](plotting-plan.md#critical-path-and-estimates) places it straight after the first release.
6. **Extend independently.** Use a paragraph-layout consumer to drive richer typography and a diagram consumer to drive
   drawing features. Keep the first public releases small enough to support. Packages work together only at the same
   version, so test Drawing.Text against the Typography in the same tree. When a Typography change alters expected glyph
   data, review each difference before recording it.

Use the standard build and test commands in the [repository guide](../CONTRIBUTING.md#build-and-test). Require x64 and
Arm64 coverage on Windows and Ubuntu, no installed fonts, no UI workload and no network during tests. Add a browser
WebAssembly client built without the `wasm-tools` workload. Measure cold start, steady-state allocations, peak memory,
output size and latency separately. Compare successive implementations on the same fixtures and hardware.
