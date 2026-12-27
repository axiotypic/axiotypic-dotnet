# Implementing Typography, Drawing and Plot

This page turns the accepted [plotting plan](plotting-plan.md) and
[drawing and typography plan](drawing-typography-plan.md) into an ordered list of pull requests. Those pages
say what to build and why. This page says how the work divides into changes, what each one must show before it
merges, and what the trials found. Where the two disagree on design, the plans win.

Each change that is not merged has an issue, under [text](https://github.com/axiotypic/axiotypic-dotnet/issues/38),
[drawing](https://github.com/axiotypic/axiotypic-dotnet/issues/39),
[plot](https://github.com/axiotypic/axiotypic-dotnet/issues/40) or
[release](https://github.com/axiotypic/axiotypic-dotnet/issues/41). The issues hold the status, the blockers and the
agreed checks. Follow the issue where it differs from the tables below, and do not record progress here.

The first release has six packages: `Axiotypic.Typography`, `Axiotypic.Typography.Fonts.DejaVuSans`,
`Axiotypic.Drawing`, `Axiotypic.Drawing.Text`, `Axiotypic.Plot` and `Axiotypic.Plot.FSharp`. It writes SVG.
Bitmaps and PNG follow in the next increment.

## What the trials showed

The riskiest assumptions were tested in throwaway code on 22 December 2026, with SDK 11.0.101. "All four runners"
means the Ubuntu and Windows machines that CI uses, x64 and Arm64. Other results come from Linux x64 only. The trial
code is not in the repository. The changes named below make each check repeatable.

### Results that support the plan

| Question | Result | Used by |
| --- | --- | --- |
| Do the names and packages work? | `Axiotypic.Plot`, its F# module `Plot` and a test project built with no warnings. OpenFontSharp 1.5.1 resolved to its `net10.0` assembly and Meziantou.Framework.Unicode 2.0.19 to its `net11.0` assembly, with no further package. | C1 |
| Do the documented examples compile? | Yes, after two missing imports were added to the [API page](plotting-api.md). All ten C# blocks and all eleven F# blocks were compiled against stub types written for the test, so this checks the calls and not the design. | C2 |
| Do frame columns and F# units work as designed? | Yes. A small binding over `IReadOnlyDataFrame` read typed columns and rejected an absent name and a wrong type. Seconds passed as a distance limit failed to compile. | P9 |
| Can the forked code move to our namespace? | Yes. After the move it still matched 50 of 50 selection cases and 33 of 56 raw cases. | T4, T7 |
| Does the text stack run on every platform? | Yes. On all four runners the prototype gave the same 50 and 33, on the ordinary runtime and under Native AOT with no warnings. A small F# program under Native AOT gave the same glyphs on all four. | T7, R2 |
| Does it run in a browser? | Yes. A C# client built without the `wasm-tools` workload matched 50 of 50 in Chromium. An F# browser client was not tried. | R2 |
| Are the reader's outlines right? | HarfBuzz 15.0.0 and OpenFontSharp agreed on all 15,690 advances in the six test faces. Outlines agreed for all but five DejaVu Sans glyphs, 2599, 2600, 2602, 2961 and 3531, which differ by at most one font unit. OpenFontSharp gave identical results on all four runners. The [earlier evaluation](typography-evaluation.md#reading-fonts-and-outlines) had not checked curves. | T1, T2, T5 |
| Do fitted lines depend on the platform? | No. 1,000 fits of 3 to 1,000 points gave the same bits on all four runners, with SIMD on and off. | P3, P5 |
| Can the known text differences be closed? | Yes, on the recorded cases. An experiment composed accents, hid invisible characters from the shaper and put them back with zero width. It matched 55 of 56. The last is the vocalized Arabic that the preview declines. A font rule that looks for a hidden character would be missed, so T10 must check for those. | T9, T10, T11 |

### Problems that change the plan

| Finding | Evidence | What this plan does |
| --- | --- | --- |
| The 20 forked files do not compile alone. | They gave 28 errors in 7 files. They need a face, a plan, a metrics table and three Unicode lookups, which come from files the fork leaves out. | T4 adds those four small contracts and the Unicode package. |
| No outline is recorded anywhere. | The case files hold glyph runs only, so an outline test would have nothing to compare with. | T2 extends the reference generator. HarfBuzz read all 15,690 outlines in under a second. A table of advances and digests is about 400 KB, against 6.7 MB for full outlines. |
| An unpublished library is not checked for XML documentation. | `IsPackable` set to `false` also turns off CS1591. An undocumented public class built cleanly, and became an error when `IsPackable` was `true`. | C1 adds a `RequireDocumentation` property. A one-line condition in `Directory.Build.targets` was enough. |
| An unpublished library could not have API lists. | The release check read every `PublicAPI.Unshipped.txt` under `src`, packable or not, and `Set-ShippedApi.ps1` would have recorded the API as shipped. Both now skip a library with `IsPackable` set to `false`. | R4 adds the lists, when the packages become packable. A library can [draft them](../CONTRIBUTING.md#public-api-baselines) sooner with `TrackPublicApi`. |
| Main can take squash merges. | Each of the twelve commits before the plan merged has one parent. Main now also takes [merge commits](../CONTRIBUTING.md#rules). | The [fork](typography-upstream.md#the-fork) needs its unchanged files in main's history. Its two commits become two pull requests, T3 and T4, so that this holds whichever way they merge. |
| The release script accepts only the license expression `MIT`. | `Assert-ReleasePackage` rejects anything else. The default face package holds a font under the [DejaVu license](https://dejavu-fonts.github.io/License.html). | B1 settles how that package states its license, and changes the script if needed. |
| `Math.Log10`, `Sin`, `Cos` and `Exp` are not the same on every platform. | On Windows 132 of 2,000 `Log10` results differed from Linux in the last binary digit. So did 112 of 2,000 pairs of sine and cosine. None differed at three decimals. `Pow` differed once, on Windows Arm64. | P4 must not choose a tick step or a label's digits by rounding a logarithm. Compare with exact powers of ten. D3 rounds every written number. |
| F# cannot pass loose arguments to a C# `params ReadOnlySpan<T>`. | `Panel.Create layer` failed to compile from F#. Wrapping the layer in a span worked. | P2 wraps such calls in the F# modules and tests each one from F#. |

## Rules for every pull request

* Open it as a draft, with a [Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/) title and
  the family as the scope: `typography`, `drawing` or `plot`. The title becomes the commit on main.
* Pass the whole-solution build and tests and `pnpm lint`. CI repeats the build and tests on Windows and Ubuntu,
  x64 and Arm64, and once without SIMD.
* Add the test that fails without the change. Show C# and F# together when the public API changes.
* Keep each library at `IsPackable` `false` until R4. Main stays releasable throughout.
* Use only packages from nuget.org and committed inputs. Tests need no network, installed font, browser or Python.
* Change a recorded reference value only in a pull request that does nothing else.

## The pull requests

The letters name the track: C for contracts, T for text, D for drawing, B for the bridge between them, P for
plots and R for release. "Needs" lists what must merge first. Engineer-weeks come from the
[accepted estimates](plotting-plan.md#critical-path-and-estimates), which are per stage. They are not split
further, because there is no measurement to split them with.

### Stage 1: contracts, 1 to 2 weeks

| ID | Change | Needs | Done when |
| --- | --- | --- | --- |
| C1 | `build: add the typography, drawing and plot families`. Give each family one library, C# and F# test projects, a README and a solution filter. Plot also gets its F# library. Add the projects to `Axiotypic.slnx` and the README's family table. Add `RequireDocumentation`. Pull request [3](https://github.com/axiotypic/axiotypic-dotnet/pull/3). | Nothing | CI passes on every runner. `dotnet pack Axiotypic.slnx` produces the same packages as before. |
| C2 | `docs(plot): settle the shared contracts`. Compile the [paired examples](plotting-api.md#one-fit-in-two-languages) against [stub signatures](plotting-contracts/README.md) and settle the [open contract points](#contract-points-to-settle-in-c2). Pull request [14](https://github.com/axiotypic/axiotypic-dotnet/pull/14). | C1 | The C# and F# examples compile. An owner of each family has approved the types that cross its boundary. |
| T1 | The [reader trial](typography-shaping-comparison.md#a-reader-trial-before-the-first-change), one week. Compare with HarfBuzz as well as OpenFontSharp. The code stays out of the solution. Merge only the recorded result. The trial chose [our own reader](typography-shaping-comparison.md#result-of-the-reader-trial). Pull request [5](https://github.com/axiotypic/axiotypic-dotnet/pull/5). | Nothing | The comparison page says whether we own the reader or use OpenFontSharp, with the counts. |

The one week for T1 is outside the stage estimate.

C1 contains:

* `typography/`, `drawing/` and `plot/`, each with `src`, `test`, a README and a solution filter that includes the
  projects it references;
* `Axiotypic.Typography`, `Axiotypic.Drawing`, `Axiotypic.Plot` and `Axiotypic.Plot.FSharp`, each with `IsPackable`
  `false` and `RequireDocumentation` `true`;
* one C# and one F# test project per family, with one passing test each;
* the `RequireDocumentation` condition in `Directory.Build.targets`;
* entries in `Axiotypic.slnx` and the README's family table, marked as in development with no package yet.

It adds no outside package and no public type.

### Stage 2: a line of text, 7 to 14 weeks

[Our own reader](typography-shaping-comparison.md#result-of-the-reader-trial) adds 2 to 3 weeks to this estimate.

| ID | Change | Needs | Done when |
| --- | --- | --- | --- |
| T2 | `test(typography): add fonts and recorded glyph runs`. Commit the redistributable test faces with source, version, hash and license. Move the case files and the [reference generator](../typography/test/Axiotypic.Typography.Tests/ReferenceValues/shape.py) into the test project. Extend the generator to record every advance and an outline digest per glyph, with a few outlines in full. Mark `*.ttf` as binary in `.gitattributes`. | C1 | Tests check every hash offline. The generator reports no difference in 114 runs and 15,690 glyphs. |
| T3 | `feat(typography): add the SharpAstro shaping source unchanged`. Copy 20 files with the provenance file and the notice. Exclude them from compilation. | C1 | A reviewer has matched all 20 hashes with [the manifest](typography-hybrid/upstream.json). Nothing else is in the change. |
| T4 | `refactor(typography): bring the shaping source into the build`. Change namespaces, headers, accessibility and formatting. Add the internal face, plan, metrics and Unicode contracts that the files call, and the Unicode package. | C2, T3 | The files compile with no suppressed rule. A made-up face runs one substitution and one position lookup. A test checks the notices against the directory. |
| T5 | `feat(typography): load a static TrueType face`. Add `FontFace.Load`, the input checks, metrics, character mapping and outlines. | C2, T1, T2 | Coverage and advances match exactly for each committed face. Outlines match, with the five known DejaVu Sans glyphs allowed one font unit. CFF, variable, color and collection fonts fail with a named diagnostic. Truncated and altered files fail without reading out of range. |
| T6 | `feat(typography): map text to runs and back`. Add normalization that keeps source ranges, graphemes and script runs. | C2, T4 | The Unicode 18 checks pass, including the [four shaping properties](typography-shaping-work.md#unicode-properties-and-source-mapping). Every output range maps to its original UTF-16 range. |
| T7 | `feat(typography): shape a run with features and languages`. Add the planner and connect the face to the forked executor. Add `TextStyle` with a language and features. | T4, T5 | 50 of 50 selection cases match. The raw comparison still gives 33 of 56, with the same cases passing. The nine invalid requests are rejected. |
| T8 | `feat(typography): lay out a single line`. Add `TextLayout.SingleLine`, `TextLine`, bounds and the `Try` form. | T6, T7 | `AV office` gives the same glyphs, ranges and advances from C# and F#. This is the [first working line](typography-production-plan.md#release-scope). Hebrew, Arabic and Indic text fails with its range and script. |
| T9 | `fix(typography): place decomposed accents`. | T8 | 12 recorded differences close. |
| T10 | `fix(typography): handle joiners, zero-width space and the soft hyphen`. | T8 | 8 recorded differences close. |
| T11 | `feat(typography): resolve variation selectors and fallback faces`. | T8 | 2 recorded differences close. `−12.5 °C` takes its minus sign from the second face. |
| T12 | `feat(typography): enforce limits and qualify the preview`. | T9, T10, T11 | Every row of the [qualification list](typography.md#what-the-first-preview-qualifies) passes or is declined by name. Each limit is tested at and just past its boundary. Parallel first use and an evicted cache entry give the same lines. |

T9 to T11 close 22 of the 23 [recorded differences](typography-shaping-work.md#case-register). The last is
vocalized Arabic, which the preview declines.

### Stage 3: pictures and SVG, 3 to 5 weeks

| ID | Change | Needs | Done when |
| --- | --- | --- | --- |
| D1 | `feat(drawing): add geometry, transforms and paths`. Add `PointD`, `VectorD`, `SizeD`, `RectD`, `Affine2D`, `Path2D` and bounds, with the five [accepted choices](#contract-points-to-settle-in-c2). Pull request [11](https://github.com/axiotypic/axiotypic-dotnet/pull/11). | C1 | Translate then scale differs from scale then translate as specified. Curve bounds include the extremes between end points. Non-finite inputs and negative sizes are rejected. A translation leaves a vector unchanged. An empty path has no bounds. `RectD.FromCorners` gives the same rectangle for either order of corners. |
| D2 | `feat(drawing): record pictures`. Add `PictureBuilder`, `Rgba32`, `Colors`, pens, clips, nested pictures, repeated symbols and rectangles filled as one path, with the [accepted choices](#contract-points-to-settle-in-c2). Pull request [23](https://github.com/axiotypic/axiotypic-dotnet/pull/23). | C2, D1 | A frozen picture is unchanged after its builder changes. Rectangles filled together are recorded as one path. `DrawPicture` rejects a transform with no inverse. |
| D3 | `feat(drawing): write SVG`. Pull request [28](https://github.com/axiotypic/axiotypic-dotnet/pull/28). | D2 | An icon with a hole, a nested clip and a rotated copy parses as XML, with stable identifiers and escaped text. The bytes are the same on a second run and under a culture that writes a decimal comma. No number is written as minus zero. Points in a rotated group and in an enlarged shape land within 0.002 units of their exact positions. |
| D4 | `test(drawing): replay pictures as pixels`. Add the raster prototype inside the test project. | D2 | The same picture at 1× and 2× puts every mark in the same logical place. Nothing in `src` references it. |

### Stage 4: text in pictures, 1 to 2 weeks

| ID | Change | Needs | Done when |
| --- | --- | --- | --- |
| B1 | `feat(typography): add the DejaVu Sans package`. Embed the unmodified font and pack its license. | T5 | The embedded file has the recorded hash. The release checks accept the license that the package states. |
| B2 | `feat(drawing): record text as outlines`. Add `Axiotypic.Drawing.Text`. | T8, D3, D4 | The [report label](drawing.md#a-standalone-drawing) has the same glyph origins in SVG and in the raster prototype. Each distinct glyph is defined once. Closing the font stream changes nothing. |

### Stage 5: figures, 8 to 14 weeks

| ID | Change | Needs | Done when |
| --- | --- | --- | --- |
| P1 | `feat(plot): snapshot typed columns`. Add `Column<T>`, validity, source rows and the array, span, series and immutable array inputs. | C2 | Changing the caller's array afterwards has no effect. Only `Column.Share` avoids a copy. |
| P2 | `feat(plot): compose layers, panels and figures`. Add the factories, keys, axes and the matching F# modules, with their signature files. | P1 | The convenience call and the explicit composition give equal figures. F# and C# exchange a `Figure`. Replacing a layer by key leaves the first figure unchanged. |
| P3 | `feat(plot): prepare points and lines`. Add `Prepare`, `TryPrepare`, linear scales, exact tables, the prepared panel and the [table emitter](plotting-rendering.md#a-second-consumer-for-tests) in the tests. | P2 | The emitter's text for the fit matches the expected file: intercept 1, slope 2, end points (0, 1) and (10, 21). A figure with two faults reports both, each with its code. A text column on a linear axis names the axis, layer and types. |
| P4 | `feat(plot): lay out a panel and write SVG`. Add ticks, margins and `PlotLayout`, with a fixed-metric text measurer for tests. | P3, D3 | **First end-to-end change.** The point at x = 1 sits 30 units into a 300-unit plot area. Layout reads only prepared panels. Domains that end on or beside a power of ten get the same ticks on every CI runner. No label ink yet. |
| P5 | `feat(plot): label figures with real text`. Add the default style, titles, culture, `PlotSvg` and the typed label diagnostics. | P4, B1, B2 | With no installed font, SVG bytes agree on every CI runner. A label in a declined script writes no output. With replacement on, `PlotLayout.Diagnostics` lists each replaced label with its text and range. A page too small for its labels returns a layout diagnostic. |
| P6 | `feat(plot): add bars, counts, rules and histograms`. | P4 | The stage chart shows 1, 0, 2 in declared order. Edges 0, 1, 4 give counts 1 and 4, densities 1/5 and 4/15 and a total area of one. Histogram bars of one color are filled as one path. |
| P7 | `feat(plot): keep exact values through scales and ticks`. Cover large integers, decimals, extreme doubles, reversed axes, constant data, clipped segments and inverse mapping. | P4 | 2⁵³ and 2⁵³ + 1 land in different places and have different labels. Decimal seconds keep a mean of 1.00000000000000005. A position maps back to its value within a stated tolerance. |
| P8 | `feat(plot): handle missing and empty data`. Add masks, nullable values, F# options and gaps. | P4 | Every kind of missing value breaks the line in the same place and keeps its source row. No usable rows gives an empty state with no invented limits. |
| P9 | `feat(plot): accept frames, tensors and measured limits`. | P3 | The [frame example](plotting-api.md#two-columns-from-a-frame) runs from C# and F#. Strided and contiguous tensors give the same table. An absent or mistyped frame column fails when it is bound. A limit in the wrong F# unit fails to compile. Measured limits and titles, set in either order, both reach the axis. |
| P10 | `feat(plot): add legends, themes and accessible text`. | P5, P6 | Light and dark themes change no data or position. Repeated layers share one legend entry. Each SVG has a title and description. |
| P11 | `docs(plot): add the paired gallery`. | P7, P8, P9, P10 | Every row of the [coverage table](#coverage-of-the-first-release) for Plot has a figure that runs from C# and F# with equal tables and SVG bytes. |

P4 and P6, replayed through D4, together make the plan's second end-to-end change. The WinUI trial can start
from P6, which supplies the stage chart. It lives outside this repository's published projects and blocks nothing here.

### Stage 6: release, 2 to 4 weeks

| ID | Change | Needs | Done when |
| --- | --- | --- | --- |
| R1 | `build: check the new packages from standalone consumers`. Follow the [Measurements package checks](../measurements/eng/README.md), which F3 makes work for any family. Add clients that use only text, only drawing, and both. | B2, P5, F3 | The text client restores no Drawing package. The drawing client restores no Typography package. No package adds a native file. A client that also references SharpAstro has no type conflict. |
| R2 | `build: publish trimmed, Native AOT and browser clients`. Cover C# and F# for the first two. F5 adds the CI job. | R1, F5 | Each client writes the same SVG as an ordinary build, with invariant globalization. The browser client builds without the `wasm-tools` workload. A client that passes its own style does not carry the default font. |
| R3 | `perf: measure text, layout and SVG`. Add benchmark projects and record the results. | T12, P11 | A results page states the hardware, inputs, time and allocations. No target is claimed before then. |
| R4 | `feat: publish Typography, Drawing and Plot`. Set `IsPackable` to `true` on all six libraries together, add the API lists for the five C# libraries and complete the READMEs and notices. | T12, P11, R1, R2, R3 | The publish rehearsal packs all six in dependency order. Each README lists what is supported and declined, and says to load only trusted fonts. The [maintenance guide](typography-upstream.md#maintenance-guide-and-test) for the forked code has passed its test. |

R4 changes all six at once because the release check rejects a package that depends on one outside the release.
The version is set in a separate [release pull request](versioning.md#publish-a-release).

## Coverage of the first release

This table checks the list above against the [first-release column](plotting-plan.md#feature-priorities) and the
[verification criteria](plotting-rendering.md#verification). A requirement with no change would be a gap.

| Requirement | Change |
| --- | --- |
| Arrays, spans, typed series and mixed-type columns | P1 |
| Frame columns, rank-one tensors and measured F# limits | P9 |
| Options, masks, gaps and empty data | P8 |
| One panel with layered points, lines and fitted lines | P2, P3 |
| Rules, category bars, interval rectangles, counts and explicit-edge histograms | P6 |
| Linear positions, fixed domains and ticks | P3, P4 |
| Category and ordinal positions | P6 |
| Exact integers and decimals, reversed axes and inverse mapping | P7 |
| Axis titles, names, descriptions, legend, light and dark themes | P5, P10 |
| SVG with outlined labels, and a default face | D3, B1, B2, P5 |
| Exact data table and summary | P3, P10 |
| Typed diagnostics for data, layout and text | P3, P5, T12 |
| Two consumers of the prepared panel | P3, P4 |
| Every [text capability](typography.md#what-the-first-preview-qualifies) qualified or declined | T8 to T12 |
| No native file, and separate text and drawing packages | R1 |
| Windows and Ubuntu, x64 and Arm64, with and without SIMD | Every change, through CI |
| Trimmed, Native AOT and browser clients | R2 |
| Benchmarks | R3 |
| WinUI trial | Outside these changes, from P6 |

## Order and staffing

```mermaid
flowchart LR
    C1 --> C2
    C1 --> T2
    C1 --> T3 --> T4 --> T7
    C2 --> T4 --> T6
    C1 --> D1 --> D2 --> D3
    T1 --> T5
    T2 --> T5
    C2 --> T5
    C2 --> T6
    C2 --> D2
    C2 --> P1 --> P2 --> P3 --> P4
    T5 --> T7
    T5 --> B1
    T6 --> T8
    T7 --> T8 --> B2
    T8 --> T12["T9 to T12"]
    D2 --> D4 --> B2
    D3 --> B2
    D3 --> P4
    B1 --> P5
    B2 --> P5
    P4 --> P5
    P4 --> P6
    P4 --> P7
    P4 --> P8
    P3 --> P9
    P5 --> P10
    P6 --> P10
    P7 --> P11
    P8 --> P11
    P9 --> P11
    P10 --> P11 --> R["R1 to R4"]
    T12 --> R
```

Of the text changes, B2 needs only T8, so figures get real labels while the harder text cases are still open. T9 to
T11 can run side by side, and so can P6 to P9. The changes that hold up the most later work are T8 and P4. Review
those first.

| People | Split | Total from the accepted plan |
| --- | --- | --- |
| Three | One on T, then B and R. One on D, then helping with P. One on P | 11 to 22 weeks |
| Two | One on T and B. One on D, then P. Both on R | 14 to 25 weeks |
| One | C, D, T, B, P, R | 22 to 41 weeks |

These totals exclude the 2 to 3 weeks for our own reader. Only the text estimate rests on a prototype.

The stage 2 estimate adds two rows of the [shaping comparison](typography-shaping-comparison.md#what-we-would-have-to-build):
3 to 6 weeks of common work and 4 to 8 weeks to maintain the adapted source. Those rows already count automated
comparisons and the table adapter, so the work that the trials added to T2 and T4 does not raise the total. Two points
remain open. The rows do not name the invisible characters in T10, although the experiment above suggests a small
change. They also exclude untrusted fonts and testing beyond one platform, so any platform-specific fix is extra. The
trials found none in the text code. They did not measure how long production work takes, so the range stands.

Estimate again after P4 and after T8, using the weeks actually spent. Record the result in the issue for that stream.

A pull request that changes the scope or the design of a change edits this page and says why.

## Contract points to settle in C2

The sketches left these open. All nineteen choices below were accepted on 22 December 2026. The design pages now follow
them, and this table keeps the reasons. The [contract signatures](plotting-contracts/README.md) write the shared types as
code. The types were approved on the same day, with
[nine smaller choices](plotting-contracts/README.md#choices-made-while-writing-the-signatures) that no page had settled.

| Point | Why it matters | Accepted choice |
| --- | --- | --- |
| Bounds in Typography | `TextLine` reports ink bounds, but Typography must not reference Drawing, which owns `RectD`. | A small `TextBounds` value in Typography. It holds left, top, right and bottom, measured from the start of the baseline with y pointing down. The bridge converts it. |
| `Plot` inside other Axiotypic namespaces | There, `Plot` means the namespace, as the [API page](plotting-api.md#small-public-surface) records. | Accept it, and repeat the `using` advice in the README. |
| `Axis` in two families | `Axiotypic.Bayesian` had a public `Axis` class for a named length. The Bayesian examples used `Axis.ForGroups` and the first plot example uses `Axis.Linear`. A C# file that imports both libraries does not compile once it names `Axis` without a qualifier. Bayesian is unpublished, so it can still change. | Rename the Bayesian class to `Dimension` before Bayesian is published. Plot keeps `Axis`. Done in pull request [8](https://github.com/axiotypic/axiotypic-dotnet/pull/8). |
| Repeated layer keys | `result.Table(key)` is ambiguous when two panels use the same key. | Report the ambiguity, as the API page now says. The first release has one panel, so this can wait. |
| Hit regions in `PlotLayout` | The [API page](plotting-api.md#small-public-surface) lists them, but hover and selection belong to a later increment. | Ship the picture and the transforms. Add hit regions with their first user. |
| Numbers in SVG | Tests compare bytes across platforms, and Windows and Linux differ in the last digit of some functions. .NET also writes a tiny negative number as `-0.000`. Rotation factors need more digits than positions: with three decimals, the far corner of a rotated 1200 × 800 group moves by up to 1 unit. | A fixed culture. Three decimals for positions and nine for rotation and scale factors. A shape drawn enlarged gets more decimals, so that enlarging it does not enlarge the rounding error on the page. Zero never has a minus sign. Quarter turns use exact values in place of sine and cosine. A value on a rounding boundary can still differ, so P5 keeps its byte comparison. |
| A frame example for the first release | The [facet example](plotting-api.md#grouping-and-small-multiples) uses a frame, but dates and facets come later. | The API page now has [one with two numeric columns](plotting-api.md#two-columns-from-a-frame). F# gets `Plot.pointsColumns`, to match `Mark.lineColumns`. |
| Axis limits that are not numbers | `Range<T>` accepts only number types, so it cannot hold dates. | Keep `Range<T>` for `Axis.Linear`. Give date axes their own factory later, so nothing has to change. |
| Diagnostics | Typography, Plot and Drawing each report typed errors. A `Notification` names one field, but a plot error needs the panel, layer, channel and row. | Separate types that carry the inner one. Each has a code, so a caller never matches message text. Drawing adds its type with the first failure that is not an argument error. Do not take a dependency on Notifications for this. |
| Displacements in Drawing | The [Drawing page](drawing.md#a-small-recording-api) separates points, displacements and sizes, but names no type for a displacement. Subtracting two points must return something, and changing that type later would break callers. | Add `VectorD`. `PointD - PointD` returns it. A translation moves a point and leaves a vector unchanged. |
| Bounds with no ink | A line of spaces has no ink. A zero rectangle at the origin would be wrong, because combining it with other bounds stretches them to the page corner. | Return `RectD?` and `TextBounds?`, with no value when there is no ink. |
| Corners in any order | `RectD` rejects negative sizes. A bar below zero, or on a reversed axis, can give its corners in the opposite order. | Add `RectD.FromCorners`, which takes two opposite corners in any order. |
| Unset transforms | In C#, `default(Affine2D)` skips the constructor and holds only zeros, so it moves every point to the origin. | Provide `Affine2D.Identity`. `DrawPicture` rejects a transform that has no inverse, which includes this one. |
| Circles | The path commands have no arc, and cubic curves only approximate a circle. Four curves miss by up to 0.03% of the radius, which is 0.08 units at a radius of 300. Eight curves miss by 0.0013 units there. | Keep the five path commands. Add an ellipse helper to `PathBuilder` that uses eight curves. A symbol stores its shape once, so the extra curves cost little. |
| Color of symbols | `DrawSymbols(symbol, positions)` does not say where the fill and outline come from. Color and size for each point arrive in a later increment. | The symbol is a `Path2D`. Each batch takes one fill and an optional outline. Add overloads with a color or size for each point later. |
| Bars that touch | A browser smooths the edges of each shape separately, so a faint line can show where two bars meet partway across a pixel. In Chromium, two black rectangles that met at x = 20.5 left a gray level of 63 there. As one path they left 0. | Add an operation that fills many rectangles as one path. A histogram uses it for bars of one color. |
| `Rgba32` or the framework's type | `System.Numerics.Colors.Rgba<byte>` in .NET 11 holds the same four bytes in the same order. It has no `==` operator and does not say which color space it uses. | Keep `Rgba32`, defined as sRGB with straight alpha. |
| Named colors | The [Drawing example](drawing.md#a-standalone-drawing) uses `Colors.White` and `Colors.Gray`, which no page defines. | A short `Colors` class with the CSS values, which SVG also uses. |
| Heat maps and images | The [feature table](plotting-plan.md#feature-priorities) puts heat maps in the next increments. The [Drawing page](drawing.md#delivery-and-verification) leaves placing a bitmap until later. | This can wait until that increment is planned. Small heat maps can use rectangles. Large ones probably need an image. |

The rows on displacements, bounds with no ink, corners, unset transforms and circles shape the types that D1 adds.

## Decisions and owners

An owner answers for the row and reviews changes to it. The owners were
[confirmed](https://github.com/axiotypic/axiotypic-dotnet/issues/4) on 22 December 2026. Frank Buckley
[reviews the Plot contracts](https://github.com/axiotypic/axiotypic-dotnet/issues/44) as a C# caller and as an F#
caller. Dates follow once the staffing is known.

| Item | Decide by | Owner |
| --- | --- | --- |
| Typography contracts, and [our own face reader](typography-shaping-comparison.md#result-of-the-reader-trial) | C2. T1 settled the reader. | Frank Buckley |
| The forked shaping source | T3 | Frank Buckley |
| The Unicode provider | T4 | Frank Buckley |
| Drawing contracts | C2 | Frank Buckley |
| Plot contracts, with a C# review and an F# review | C2 | Frank Buckley |
| How the default face package states its license | B1 | Frank Buckley |
| [Checkpoint](drawing-typography-plan.md#when-to-reconsider-native-libraries): shaping quality and cost | T12, or once stage 2 has taken 16 to 17 weeks, which includes our own reader | Frank Buckley |
| Checkpoint: raster speed | The first dense plot in the bitmap increment | Frank Buckley |
| Checkpoint: age of each outside source | R4, then every six months | Frank Buckley |
| Whether to wait for one more upstream release before the first preview | Decided: do not wait | Frank Buckley |

For the last row, read whatever upstream has released by R4 and take the fixes we need. Do not hold the release for
more.

## Risks to watch

| Risk | First sign | Response |
| --- | --- | --- |
| Text takes longer than estimated | T7 does not reproduce 50 of 50 and 33 of 56 | Stop and compare with the prototype before starting T9. Figures continue on fixed metrics. |
| The prepared panel is missing something | Layout needs to read the figure in P4 to P8 | Add the member and print it in the emitter. Do not reach around the contract. |
| SVG bytes differ between platforms | The P5 comparison fails on one runner. The trials found last-digit differences on Windows | Compare the numbers before formatting. Fix the calculation or the rounding rule, and do not loosen the test to a tolerance without a recorded reason. |
| Large fixtures slow every clone | T2 or T6 adds more than a few megabytes | The six fonts used so far total 2.2 MB. Check the size of the Unicode test files before committing them, and keep only the versions in use. |
| The default font reaches applications that do not use it | R2 finds it in a trimmed client | Move the style-free calls to a separate package, as the plan allows. |

## After the first release

Start the bitmap increment, estimated at 4 to 8 weeks. Turn the raster prototype into
`Axiotypic.Drawing.Raster` in this order: coverage and strokes, compositing, pixel buffers, then PNG. Use the
100,000-point scatter as its workload and set the render-time budget from the first benchmark. Write its list of
pull requests when R4 merges, using what P4 to P11 showed about the picture contract.
