# Contracts between Typography, Drawing and Plot

These signatures are what the three families need from each other, written as C# and F# that compiles. They are
the agreed copy for C2 in the [implementation plan](../plotting-implementation-plan.md#stage-1-contracts-1-to-2-weeks).
Most members throw. The F# functions in [Plot.fs](FSharp/Plot.fs) have bodies, because they show that one family can use
another through its public types.

A member appears here only if an example or another family calls it. Each family will add more.

## Check the examples

Use the SDK that [global.json](../../global.json) names.

```shell
dotnet run --file docs/plotting-contracts/Check.cs
```

This compiles every C# and F# example on the [typography](../typography.md), [drawing](../drawing.md) and
[plotting](../plotting-api.md) pages and in the [Plot README](../../plot/src/Axiotypic.Plot/README.md). It also
compiles each call in the table of [typed input paths](../plotting-api.md#typed-input-paths). It reads the code from the
pages. An error names the page and line. CI runs the same script.

Open a code block on those pages with `csharp`, `fsharp` or `text` straight after three backticks, at the start of the
line. The script stops at any other form, so it cannot skip an example unnoticed.

The check shows that names, types and overloads fit together in both languages. It runs nothing, so it says nothing
about behavior. It leaves out the two C# blocks on the [rendering page](../plotting-rendering.md). One sketches types
that stay internal, and the other needs the Windows App SDK.

## Shared types

The owner of the three families approved these types on 22 December 2026. The owner of a family also approves any
later change to the types that leave it.

| From | To | Types |
| --- | --- | --- |
| Typography | The text bridge | `TextLine`, `TextBounds`, `GlyphRun`, `TextRange`, `PositionedGlyph`, `GlyphOutline`, `OutlineSegment`, `OutlineSegmentKind`, `FontFace` |
| Typography | Plot | `TextStyle`, `FontFeature`, `UnsupportedText`, `TextLayout`, `TextLine`, `TextBounds`, `TextDiagnostic`, `TextDiagnosticCode`, `TypographyException`, `DejaVuSans` |
| Drawing | The text bridge | `PictureBuilder`, `PathBuilder`, `Path2D`, `FillRule`, `PointD`, `RectD`, `Rgba32` |
| Drawing | Plot | The types in the row above, with `VectorD`, `SizeD`, `Affine2D`, `Colors`, `Pen`, `Picture`, `SvgWriter`, `SvgOptions` and the bridge's `DrawText` and `ToRectD` |
| Plot | Applications, in C# and F# | `Figure`, `PreparedFigure`, `PlotLayout`, `PanelLayout`, `PlotScale`, `PlotDiagnostic`, `PlotDiagnosticCode`, `PlotException`, `PlotSvg` and the factories that the examples call |

Plot also takes `Range<T>` from Core, and `LinearRegressionResult`, `DataPoint<T>`, `IReadOnlySeries<T>` and
`IReadOnlyDataFrame` from Numerics. The check uses the real libraries for those.

## Choices made while writing the signatures

The plan records [nineteen accepted choices](../plotting-implementation-plan.md#contract-points-to-settle-in-c2).
Writing the signatures raised the points below, which no page had settled. All nine choices were accepted on
22 December 2026.

The geometry, transform and path types came with D1, in pull request
[11](https://github.com/axiotypic/axiotypic-dotnet/pull/11). The color, pen and picture types came with D2, in pull
request [23](https://github.com/axiotypic/axiotypic-dotnet/pull/23). The SVG writer came with D3, in pull request
[28](https://github.com/axiotypic/axiotypic-dotnet/pull/28). The font, outline and diagnostic types came with T5, in
pull request [185](https://github.com/axiotypic/axiotypic-dotnet/pull/185). `DejaVuSans` came with B1, in pull request
[201](https://github.com/axiotypic/axiotypic-dotnet/pull/201). The style and feature types came with T7, and the line
with its runs, glyphs and bounds with T8. None of them has a stub here, and the check uses the real libraries. D1 chose
`first.Then(second)`, angles in degrees and a fill rule given to the `PathBuilder` constructor, and the examples here
use all three.

D2 also added to the approved signatures. Each `PictureBuilder` method that takes a span now has an overload that takes
an array, because F# does not convert an array written inside a call to a span. The owner approved this on
22 December 2026.

The text bridge came with B2, with the approved signatures of `DrawText` and `ToRectD`. The stub gave each size of a glyph
its own path. The library keeps glyphs in font units and scales the picture around them, so that a file defines each glyph
once. It holds the original text in an internal type of Drawing.

`Column<T>` and the `Copy`, `Share` and `FromSeries` factories came with P1. The check uses the real library for those.
`Copy` also has an overload that takes an array, for the same reason as in D2.

T7 added `TextStyle.Language`, `TextStyle.Features` and the record `FontFeature`. A language is a BCP 47 tag, and a
feature is an OpenType tag with a whole number. T7 also added the codes `UnsupportedLanguage`, `UnsupportedFeature` and
`UnsupportedLookup` to `TextDiagnosticCode`.

T8 kept the approved signatures of `TextLayout`, `TextLine`, `TextBounds`, `GlyphRun` and `PositionedGlyph`. It added
three members that they lacked:

| Addition | Reason |
| --- | --- |
| `GlyphRun.TextRanges` and the record `TextRange` | A caller could not find the text of a glyph, such as the three letters of a ligature. The ranges are beside the glyphs, so `PositionedGlyph` keeps its six values. |
| `TextDiagnostic.Faces` | The error for a script or a character must give the faces tried, and a `FontFace` has no name to put in the message. |
| The code `LineBreak` | No code fitted a line break. `InvalidText` means text that is not valid UTF-16. |

`Layer`, `Mark`, `Axis`, `Panel`, `Figure` and `Plot` came with P2, with their F# modules. The members that later changes
add stay here as extensions of the real types. P2 also added to the approved signatures:

| Addition | Reason |
| --- | --- |
| `Layer.Key`, `Panel.Layers` and `Figure.Panels` | The [API page](../plotting-api.md#small-public-surface) asks for read-only access to layers. |
| `ReplaceLayer` on `Panel` and on `Figure` | It asks for a way to replace a layer by its key. |
| `Equals` on each of these types and on `Column<T>` | A short call and an explicit composition must give equal figures. |
| `Panel.create` and `Mark.pointsColumns` in F# | F# cannot pass several layers to `Panel.Create`, and had no way to make a layer of points. |

`Figure.Prepare` and `Figure.TryPrepare` came with P3, with `PreparedFigure`, `PreparedTable`, `PlotDiagnostic`,
`PlotDiagnosticCode`, `PlotException` and the F# functions `Figure.prepare` and `Figure.tryPrepare`. P3 added nothing to
the approved signatures. These members stay here until the changes that need them:

| Member | Change |
| --- | --- |
| `Label` and `Text` on `PlotDiagnostic`, and the code `UnsupportedLabel` | P5 |

`Layout` and `TryLayout` on `PreparedFigure` came with P4, with `PlotLayout`, the code `NotEnoughSpace` and the F# function
`Figure.tryLayout`. P4 also added the transforms, which had no approved signature:

| Addition | Reason |
| --- | --- |
| `PlotLayout.Panels`, a list of `PanelLayout` | `Figure.Panels` is a list too. Grids can then add panels without a change to this type. |
| `Key`, `PlotArea`, `X` and `Y` on `PanelLayout` | `PlotArea` places things relative to the panel. A scale is null when its axis has no limits. |
| `PlotScale.ToPosition` | It turns a value of any number type into a position on the page. |

`Source` and `Column.FromTensor` came with P9, with the F# modules `Source` and `MeasuredPlot`, the type
`MeasuredPanel` and the function `Column.ofTensor`. P9 also added to the approved signatures:

| Addition | Reason |
| --- | --- |
| `Source.Column<T>(int)`, and `Source.columnAt` in F# | The [API page](../plotting-api.md#typed-input-paths) asks for columns by name or position. Two columns can share a name. |
| `MeasuredPlot.points` and `MeasuredPlot.withXLimits` | A scatter plot and the horizontal axis have units too. |
| `lineDecimal`, `pointsDecimal`, `withXLimitsDecimal` and `withYLimitsDecimal` in `MeasuredPlot` | The [API page](../plotting-api.md#units-and-measurement-scales) asks for a decimal path. |

An axis with no title takes the name that its columns share, because the
[frame example](../plotting-api.md#two-columns-from-a-frame) asks for it. If two columns on the axis have different
names, the axis has no title.

`Column.FromNullable` and the F# function `Column.ofValueOptions` came with P8. P8 also added to the approved signatures:

| Addition | Reason |
| --- | --- |
| `Column.FromNullable` for an array | F# does not convert an array to a span of nullable values. |
| `Column.Copy(values, present)`, and `Column.ofMasked` in F# | The [rendering page](../plotting-rendering.md#missing-values-and-alignment) treats a false flag as a missing value. The name `present` is the one that `MeasuredColumn.Project` uses. |
| `Column.ofOptions` in F# | The [API page](../plotting-api.md#make-the-language-boundary-deliberate) asks for `option` as well as `voption`. |
| `PreparedFigure.IsEmpty` | An axis with fixed limits has a scale, so a caller could not tell that a figure has no data. |

Until P5 draws the labels, `Layout` estimates their room from `TextStyle.Size` and reads nothing else from the style.

P7 added these, which had no approved signature:

| Addition | Reason |
| --- | --- |
| `Axis.Reversed`, and `Axis.reversed` in F# | The limits stay in order, so `Range<T>` needs no change. |
| `PlotScale.ToValue` | It turns a position back into a value of the type that the caller asks for. |
| `PlotDiagnosticCode.PrecisionLoss` | It is in `PlotLayout.Diagnostics` when different values of a layer share a position. |

These are the nine choices that the owner accepted with the first signatures.

| Point | Accepted choice | Reason |
| --- | --- | --- |
| Where the bridge finds the font size | `GlyphRun` holds the face and the em size. | The bridge receives only the line. It cannot scale an outline without the size, and no page listed one. |
| How a glyph outline is read | `GlyphOutline.Segments` is one flat list. Each segment has a kind, an end point and up to two control points, as `double`. | Typography cannot return a Drawing path. A scaled part of a glyph can have coordinates that are not whole numbers. |
| Type of a glyph number | `int` | F# callers then need no casts or suffixes. |
| How to ask for a replacement glyph | `TextStyle.UnsupportedText`, which is `Reject` unless set to `Replace`. | Plot already receives a style, so it needs no option of its own. |
| Shape of the `Try` methods | Each returns `bool` and gives the result and an immutable array of diagnostics as `out` values. The method that throws puts the same array in its exception. | C# has this pattern already. F# reads it as a tuple, and the Plot modules turn it into a `Result`. |
| Type of a diagnostic code | One `enum` for each family. | The compiler checks the names, and F# can match on them. |
| Diagnostics from Drawing | None yet. Drawing throws standard .NET exceptions. | They report a mistake in the call, a result too large for a double, or pictures nested too deep for the stack. None needs a code for a caller to match. Add a type with the first failure that does. |
| What builder methods return | Nothing. | The F# examples put one call on each line. If a call returned the builder, F# would report a discarded result (FS0020). |
| Optional parameters | None on a method that has overloads. `DrawSymbols` has overloads with an outline and without. | The package rules reject two overloads that both have optional parameters (RS0026), and `DrawSymbols` will gain more overloads for color and size. |

## Left for later changes

* **Culture for labels.** P5 adds it. The calls that take a size and a style have no place for it yet.
* **Several faces in one style.** T11 adds the ordered set of fallback faces.
* **Bitmaps.** [Raster.cs](CSharp/Raster.cs) only lets the pages compile. The bitmap increment settles those types.

## When a real type arrives

A change that adds one of these types to a library deletes its stub here and references the library in its place. The
same examples then compile against the real type. Delete this directory when no stub is left, and move the check and
[its tests](../../eng/test/Axiotypic.Engineering.Tests/DesignPageTests.cs) to the Plot tests.
