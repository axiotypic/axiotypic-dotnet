# Taking Axiotypic.Typography to production

**Accepted on 22 December 2026.** Ship one managed `Axiotypic.Typography` library. The managed
direction is [confirmed](drawing-typography-plan.md#reconsidered-in-december-2026). There are three
components. OpenFontSharp reads supplied fonts, unless the [reader
trial](typography-shaping-comparison.md#a-reader-trial-before-the-first-change) replaces it. A
one-time fork of a SharpAstro subset executes OpenType lookups. Meziantou provides versioned Unicode
properties and algorithms. We own the face lifetime, source mapping, feature plans, fallback, line
layout, diagnostics and public C# and F# contracts. Drawing.Text consumes positioned glyphs and
outlines. Plot is the first integration. A headless report is the second client and proves that
measuring text needs no drawing assembly.
The [prototype](typography-hybrid/README.md) establishes feasibility. This document records
the implementation plan. No production project or vendored source has been added yet.
Treat the [known shaping gaps](typography-shaping-work.md#case-register) as managed implementation
work. Apply the [native dependency criteria](drawing-typography-plan.md#when-to-reconsider-native-libraries)
if a required case proves impractical to support.

| Start here | What it settles |
| --- | --- |
| [Public API and units](typography.md) | Face ownership, text ranges, design units, baselines and consumer examples |
| [Owning the forked source](typography-upstream.md) | Exact source boundary, notices, the one-time fork and how a later upstream fix is taken |
| [Adopting means owning](#adopting-means-owning) | How mature each upstream is, who owns it here and when a pin is too old |
| [Shaping work and acceptance tests](typography-shaping-work.md) | All 23 observed differences, script support and tests for each fix |
| [Replay and inputs](typography-hybrid/README.md#replaying-locally) | How to run both source configurations today |
| [Skia and HarfBuzz review](typography-skia-review.md) | How native shaping and rendering would each affect the plan, measured separately |

## Release scope

| Milestone | Useful result | Boundary |
| --- | --- | --- |
| First working line | C# and F# load one static face and get identical IDs, UTF-16 spans, advances and unscaled outlines for `AV office`. | Start with a synthetic face and one real face. Run offline after restore. |
| First preview | A caller can measure and draw horizontal scientific labels, align a numeric column and select tabular figures. | Explicit trusted static TrueType fonts, documented Latin and Greek repertoire, tested Cyrillic language systems, single lines, explicit fallback, run-wide features. The [qualification list](typography.md#what-the-first-preview-qualifies) names every capability the preview must pass and every one it declines. It closes 22 of the 23 recorded differences. |
| Stable text library | A report and a chart agree on the same lines across operating systems and both languages. | Require the preview gates plus qualified bidirectional single lines, mixed-script fallback, documented supported Arabic and Hebrew cases, versioned behavior and resource limits. |
| Later increments | A real paragraph client drives line fitting, truncation, selection and caret APIs. Additional writing systems and font formats have their own acceptance suites. | Scope Indic shaping, variable and color fonts, CFF, vertical text, numeric alternates and feature ranges separately. |

The milestone boundaries describe what works. They are not version labels, because
every Axiotypic package takes the [shared version](versioning.md#one-version). Publish a capability table
in the package README. Until a capability is qualified, return a structured unsupported result with its
original source range. A font containing the requested character does not establish support for the shaping model.
Keep the Arabic and Hebrew tests running from the first change, even where the preview must
decline the run. Make arbitrary untrusted fonts a separate admission decision after the reader
and executor can enforce their budgets.

## Adopting means owning

Each upstream below is small enough that we must be able to carry it alone. The facts are as
read from the public repositories and NuGet on 21 December 2026.

| Upstream | What we take | Maturity | What we assume |
| --- | --- | --- | --- |
| OpenFontSharp 1.5.1 | A package for tables, mapping, metrics and outlines | Repository opened January 2024. One maintainer. Latest release 14 December 2026. MIT, with imported reader files under Apache-2.0, MIT, BSD and FreeType terms | We may have to fix or replace it. The reader trial decides whether to depend on it at all |
| SharpAstro Fonts.Lib at the pinned revision | Twenty source files, forked once | Repository opened April 2026. One contributor and 151 commits. MIT | The files are ours from the fork onward. Upstream is a source of ideas |
| Meziantou.Framework.Unicode 2.0.19 | A package for Unicode 18 data and algorithms | Part of a multi-package project maintained since 2017. Latest release 6 December 2026 | Dependable. The fallback is tables generated from the public Unicode data |

* **Name an owner** for each row before the first change. The owner reads upstream changes,
  keeps the notices right and answers for the code in review.
* **Check the age of each pin** at every release and at least every six months. A pin more than
  twelve months old that lacks a fix we need, or an archived upstream, forces a recorded
  choice. Take the code in, replace it or reach the [native checkpoint](drawing-typography-plan.md#when-to-reconsider-native-libraries).
* **Budget the upkeep.** Carry a maintenance line for the fork and the reader in every release
  plan. The delivery estimates exclude it.

## Repository shape

Follow the [family layout](../README.md#layout-of-a-family). Keep the forked implementation
inside the one text assembly. The [publisher](../.github/workflows/publish.yml)
packs every packable project in the solution, so the default face is a second project under `src`
and the reference generator sits with the tests.

```text
typography/
  typography.slnf
  src/Axiotypic.Typography/
    Axiotypic.Typography.csproj
    PublicAPI.Shipped.txt   PublicAPI.Unshipped.txt
    README.md
    THIRD-PARTY-NOTICES.txt
    Fonts/   Text/   Layout/
    Internal/Unicode/   Internal/Planning/   Internal/Shaping/
    Internal/SharpAstro/
  src/Axiotypic.Typography.Fonts.DejaVuSans/
  test/Axiotypic.Typography.Tests/
    ReferenceValues/   pyproject.toml, uv.lock and shape.py
  test/Axiotypic.Typography.FSharp.Tests/
  test/Fixtures/
  benchmarks/Axiotypic.Typography.Benchmarks/
```

* Take the root properties and the [shared version](versioning.md#one-version). Never set a version in the
  family. Add a `Directory.Build.props` only if it needs other settings. Set `IsPackable` to `false` until
  the preview gates pass, then record the [public API](../README.md#public-api-baselines). Add projects to
  [Axiotypic.slnx](../Axiotypic.slnx) and the family filter. Inherit `$(LibraryTargetFrameworks)`,
  XML documentation, analyzers and warnings as errors. Follow the repository's test setup for
  both `*.Tests` projects.
* Start with the tested [OpenFontSharp 1.5.1](https://www.nuget.org/packages/OpenFontSharp/1.5.1)
  and [Meziantou.Framework.Unicode 2.0.19](https://www.nuget.org/packages/Meziantou.Framework.Unicode/2.0.19)
  versions in [Directory.Packages.props](../Directory.Packages.props). Verify resolution to the
  `net10.0` reader and `net11.0` Unicode asset. Recheck on every target change. The previously
  examined `net10.0` Unicode asset contained a platform import.
* Keep the production build self-contained after public NuGet restore. Commit permitted fixture
  inputs with provenance and expected results. No source checkout, font download, installed
  font, native shaper, PowerShell, JavaScript or Python is needed for normal builds or tests.
  Separate the optional experiment from the ordinary build.
* Move the [reference generator](typography-reference/shape.py) into `ReferenceValues` with its
  `pyproject.toml` and `uv.lock`. It follows the repository's
  [recorded reference workflow](../README.md#update-the-python-reference-values). It checks or
  rewrites the HarfBuzz glyph runs and runs only when a maintainer asks.

## Contracts to freeze first

Agree on small testable values before assigning implementation files. Use the synthetic
[coordinate fixture](drawing-typography-reference.fsx) and [recorded vectors](typography-hybrid/cases.json)
to develop across these boundaries.

| Boundary | Contract between teams | Invariant |
| --- | --- | --- |
| Face to executor | One immutable face identity, bounded `ReadOnlyMemory<byte>` table slices, scalar and variation-sequence mapping, horizontal metrics, outline reader | A substituted glyph uses the same font instance for advances and ink. No stream lifetime leaks. |
| Unicode to layout | Validated original UTF-16 ranges, scalar values, grapheme and legal break boundaries, levels, script and language candidates | Preserve source spans across composition, reordering, invisible controls and fallback. One logical run may have several visual pieces. |
| Planner to executor | Immutable ordered lookup stages, masks, selected GSUB and GPOS systems, required and optional feature choices | A shared lookup executes once per stage. Feature overrides cannot disable a required lookup or apply every Arabic positional form. |
| Executor to layout | Face-local glyph IDs, signed design-unit offsets and advances, component and cluster links, unsafe break boundaries and diagnostics | Initialize advances from substituted glyphs. Apply deltas once. Preserve original ranges even for zero-output clusters. |
| Layout to clients | Owned lines with visual runs, baseline metrics, ink, advance and source mappings. A separate outline view in font units. | Scale positions once. Drawing.Text scales and flips the raw outlines. SVG and bitmap consume the same layout. |

Use `Rune.DecodeFromUtf16`, checked integer indices and `ReadOnlySpan<T>` for synchronous
operations. Keep positions in design units until layout converts to `double` logical units.
Use immutable owned arrays or read-only views at the public boundary. Return pooled buffers
only after copying results. Use per-operation scratch space and bounded per-face plan caches.
Test concurrent cold reads before sharing lazily initialized reader state. A cache eviction or
a failed layout must leave previously returned lines valid.

Provide ordinary strings, arrays, streams and simple overloads usable from C# and F#. Pair
throwing APIs with a typed result carrying error code, source range and relevant face, table
or feature. Test F# type inference, pattern matching on outcomes and pipeline use before
freezing the API. Keep .NET provider types, mutable arrays, HarfBuzz syntax and boolean
direction switches out of the public contract. Add an F# companion only where the compiled
consumer demonstrates a concrete need.

## Parallel delivery

The first change establishes the family, test fixtures and contract tests. Each row below
can then progress independently using the listed stand-in. Each team owns its directory and
its tests. One integrator owns solution files, public API review and the release checklist.

| Workstream | Start immediately with | Deliver and hand off |
| --- | --- | --- |
| Fork and executor | Pinned 20-file selection, original 27-file comparison and a fake metric provider | One reviewed fork with recorded provenance, then named language enumeration, work counters and supported lookup diagnostics. Own every later edit inside `Internal/SharpAstro`. |
| Face reader and outlines | Static sfnt fixtures with known table offsets and metrics | One snapshot, preflight, OpenFontSharp adapter, coverage and outline tests. Exercise empty glyphs, composite alignment, implied points and counters. Supply faces to planning and fallback. |
| Unicode and source maps | Versioned UCD vectors and recorded logical ranges | Single Unicode 18 provider, cluster-preserving normalization, script resolution, line opportunities and paragraph levels. Supply mapped runs to shaping and layout. |
| Features and languages | Synthetic feature tables, the [trial planner](typography-hybrid/Planning.cs) and 50 selection cases | Typed features, independent language-system resolution, bounded cache, immutable plans and diagnostics. Work against the executor's table visitor. |
| Shaping correctness | Raw positions, synthetic glyph classes and the [case register](typography-shaping-work.md#case-register) | Parallel fixes for controls, variation sequences and marks. Take changes to lookup execution through the source owner. Verify widths, source spans and ink. |
| Layout and fallback | Synthetic shaped runs, RTL clusters and a two-face column | Font selection, bounded retries, visual order, baseline and ink calculations, stable public lines. Supply measured lines to both clients. |
| Consumers and release evidence | Fixed-metric labels, one F# report and a C# axis | Public contract tests, package smoke clients, the default face package, agreement between SVG and the raster prototype, benchmarks, platform checks and notices. Test against packed artifacts before release. |

### Merge order and dependencies

1. **Foundation.** Land the project skeleton, fixture policy, source-range examples, supported
   input matrix and the shared result types. Assign a reviewer for each contract. Verify the
   empty family builds in the same CI matrix as the rest of the repository.
2. **Baseline.** Land the fork as [two commits](typography-upstream.md#the-fork), the selected
   files unchanged and then the mechanical edits. Functional changes follow separately. Bind it to
   the real face reader and planner. Run both languages against `AV office`, recover the
   `ffi` range and compare all 50 targeted cases. Preserve the raw 56-case baseline. No
   reference regeneration in this change.
3. **Correctness.** Integrate the Unicode and range pipeline first. Then merge controls,
   variation lookup, fallback and attachment changes individually. Parallel branches use
   the same fixture IDs and expected semantics. Reconcile mark order with RTL processing
   before enabling a script. Keep the low-level comparison runnable after integration.
4. **Consumer preview.** Deliver the [report column](typography.md#first-independent-use)
   and a labeled chart. Both must measure `−12.5 °C` with Noto Sans followed by DejaVu
   Sans, a tabular column in Inter and a decomposed accent. Reuse the exact same line for
   measuring, rotation, the SVG exporter and the raster prototype. The Typography build has no
   dependence on Drawing.
5. **Stable release.** Remove capability restrictions only when the matching evidence is in
   the package. The publisher pushes Typography before Drawing.Text and Plot, because it follows
   the dependencies. Fix a regression by restoring the last known source and dependency set and
   releasing the next shared version.

The longest dependency chain is face and source identity → planned execution → mapped
fallback and line metrics → real consumers → package qualification. Start Unicode, test
data and both clients alongside the source import. If staffing is limited, combine source
maintenance with faces, Unicode with shaping, and layout with consumer verification.
Re-estimate after the first integrated line. The earlier
adapter estimates exclude the release and long-term maintenance work listed here. The
[cross-family order](plotting-plan.md#critical-path-and-estimates) shows where this chain sets
the date of the first plotting release.

## Release checklist

* **Correctness.** Require 50/50 selection cases, all versioned Unicode checks, the nine
  invalid-request checks and a disposition for every earlier case. Reject new unexplained
  differences. A documented unsupported diagnostic is acceptable only outside the release
  capability matrix. Require all cases within the claimed scope to meet their semantic tests.
* **Resource safety.** Check input bytes before copying or allocating, integer ranges and
  table boundaries before slicing, composite depth and expanded points, nested lookup depth,
  substitution growth, total operations, fallback attempts and cache bytes. Exercise limits
  at and just past each boundary. Translate exhausted budgets to a stable error. A silent
  no-op or partial success is a failure. Record which limits cannot be enforced inside a
  dependency and restrict the trust boundary accordingly.
* **Concurrency and cost.** Test simultaneous first use, repeated labels, distinct strings,
  cache churn, cancellation and exceptions. Measure allocations, cold and warm timings, peak
  and retained bytes on fixed corpora. Establish a baseline before pooling or SIMD work.
  Review significant changes against the same hardware and inputs. No throughput target
  has been measured yet.
* **Packaging.** Test the family and full solution using the [standard commands](../README.md#build-and-test).
  Exercise the [Windows and Ubuntu x64 and Arm64 matrix](../.github/workflows/ci.yml).
  Inspect the NuGet dependency graph, public API, source and data notices, native assets,
  imports and reachable compression paths. Publish small ordinary, [trimmed](https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/prepare-libraries-for-trimming)
  and [Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)
  consumers and compare with a runtime-only baseline. Require identical label results and
  no additional native font, graphics, codec or platform dependencies. Verify operation
  without OS fonts or platform discovery, including invariant globalization. Publish a browser
  WebAssembly client without the `wasm-tools` workload and compare its label results.
* **Ownership readiness.** A second maintainer must build, explain and change the forked files
  with no upstream tree to hand. Check each pin against the [aging rule](#adopting-means-owning).
  Record the fork revision, package versions, Unicode version, supported scripts and intentional
  metric changes in the package README. All packages share one page of release notes, so
  summarize there only what a user must act on.
