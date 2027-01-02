# Contracts between Typography, Drawing and Plot

The three families are Typography, Drawing and Plot. Their owner approved the types that pass between them before the
libraries had them, for C2 in the [implementation plan](../plotting-implementation-plan.md#stage-1-contracts-1-to-2-weeks).
The libraries now have all of those types. This directory holds what is left.

* **The check.** It compiles the examples on the design pages against the real libraries.
* **Stubs.** `Figure.FacetColumns`, `Layer.GroupBy`, `Layer.ColorBy` and the enum `SharedScale` are approved but not yet
  written. So is `SurfacePanel.WithFloorLines`, from the [design for surfaces](../plotting-api.md#surfaces). Their C#
  bodies throw. The F# functions in [Plot.fs](FSharp/Plot.fs) call them, to show that F# can.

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
about behavior. It leaves out the code on the [rendering page](../plotting-rendering.md), where the WinUI example needs
the Windows App SDK.

## Shared types

The owner of the three families approved these types on 22 December 2026. The owner of a family also approves any
later change to the types that leave it.

| From | To | Types |
| --- | --- | --- |
| Typography | The text bridge | `TextLine`, `TextBounds`, `GlyphRun`, `TextRange`, `PositionedGlyph`, `GlyphOutline`, `OutlineSegment`, `OutlineSegmentKind`, `FontFace` |
| Typography | Plot | `TextStyle`, `FontFeature`, `UnsupportedText`, `TextLayout`, `TextLine`, `TextBounds`, `TextDiagnostic`, `TextDiagnosticCode`, `TextDiagnosticSeverity`, `TypographyException`, `DejaVuSans`, `NotoSansMath` |
| Drawing | The text bridge | `PictureBuilder`, `PathBuilder`, `Path2D`, `FillRule`, `PointD`, `RectD`, `Rgba32` |
| Drawing | Plot | The types in the row above, with `VectorD`, `SizeD`, `Affine2D`, `Colors`, `Pen`, `Picture`, `SvgWriter`, `SvgOptions` and the bridge's `DrawText` and `ToRectD` |
| Drawing.Raster | Applications, in C# and F# | `Rasterizer`, `RasterBitmap`, `PngWriter` and `MixedSvgWriter` |
| Plot | Applications, in C# and F# | `Figure`, `PreparedFigure`, `PlotLayout`, `PanelLayout`, `PlotScale`, `PlotDiagnostic`, `PlotDiagnosticCode`, `PlotException` and the factories that the examples call |
| Plot.Raster | Applications, in C# and F# | `WritePng`, `ToBitmap` and `WriteSvg` with bitmap layers on `Figure` and `PlotLayout` |

Plot also takes `Range<T>` from Core, and `LinearRegressionResult` from Statistics, and `DataPoint<T>`,
`IReadOnlySeries<T>` and `IReadOnlyDataFrame` from DataFrames. The check uses the real libraries for those.

## Choices made while writing the signatures

The plan records [nineteen accepted choices](../plotting-implementation-plan.md#contract-points-to-settle-in-c2).
Writing the signatures raised nine more, which no page had settled. The owner accepted them on 22 December 2026.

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

## Additions since the approval

The libraries needed members that the approved signatures lacked.

| Addition | Reason |
| --- | --- |
| An overload with an array for each method of `PictureBuilder` and `Column.Copy` that takes a span, and for `Column.FromNullable` | F# does not convert an array written inside a call to a span. |
| `TextStyle.Language`, `TextStyle.Features`, `FontFeature` and the codes `UnsupportedLanguage`, `UnsupportedFeature` and `UnsupportedLookup` | A language is a BCP 47 tag, and a feature is an OpenType tag with a whole number. |
| `GlyphRun.TextRanges` and the record `TextRange` | A caller could not find the text of a glyph, such as the three letters of a ligature. The ranges are beside the glyphs, so `PositionedGlyph` keeps its six values. |
| `TextDiagnostic.Faces` | The error for a script or a character must give the faces tried, and a `FontFace` has no name to put in the message. |
| `TextDiagnostic.Severity`, `TextDiagnosticSeverity` and `TypographyException.PrimaryDiagnostic` | A warning can come before the error that stops a line, so the first diagnostic does not always say why there is no line. |
| The code `LineBreak` | No code fitted a line break. `InvalidText` means text that is not valid UTF-16. |
| `Layer.Key`, `Panel.Layers` and `Figure.Panels` | The [API page](../plotting-api.md#small-public-surface) asks for read-only access to layers. |
| `ReplaceLayer` on `Panel` and on `Figure` | It asks for a way to replace a layer by its key. |
| `Equals` on `Layer`, `Panel`, `Figure`, `Axis` and `Column<T>` | A short call and an explicit composition must give equal figures. |
| `Panel.create` and `Mark.pointsColumns` in F# | F# cannot pass several layers to `Panel.Create`, and had no way to make a layer of points. |
| `PlotLayout.Panels`, a list of `PanelLayout` | `Figure.Panels` is a list too, so a grid needs no other type. |
| `Key`, `PlotArea`, `X` and `Y` on `PanelLayout` | `PlotArea` places things relative to the panel. A scale is null when its axis has no limits. |
| `PlotScale.ToPosition` | It turns a value of any number type into a position on the page. `FromPosition<T>` gives the value at a position. |
| `Source.Column<T>(int)`, and `Source.columnAt` in F# | The [API page](../plotting-api.md#typed-input-paths) asks for columns by name or position. Two columns can share a name. |
| `MeasuredPlot.points` and `MeasuredPlot.withXLimits` | A scatter plot and the horizontal axis have units too. |
| `lineDecimal`, `pointsDecimal`, `withXLimitsDecimal` and `withYLimitsDecimal` in `MeasuredPlot` | The [API page](../plotting-api.md#units-and-measurement-scales) asks for a decimal path. |
| `Column.Copy(values, present)`, and `Column.ofMasked` in F# | The [rendering page](../plotting-rendering.md#missing-values-and-alignment) treats a false flag as a missing value. The name `present` is the one that `MeasuredColumn.Project` uses. |
| `Column.ofOptions` in F# | The [API page](../plotting-api.md#make-the-language-boundary-deliberate) asks for `option` as well as `voption`. |
| `PreparedFigure.IsEmpty` | An axis with fixed limits has a scale, so a caller could not tell that a figure has no data. |

An axis with no title takes the name that its columns share, because the
[frame example](../plotting-api.md#two-columns-from-a-frame) asks for it. If two columns on the axis have different
names, the axis has no title.

## When a real type arrives

A change that adds one of these types to a library deletes its stub here and references the library in its place. The
same examples then compile against the real type. Delete this directory when no stub is left, and move the check and
[its tests](../../eng/test/Axiotypic.Engineering.Tests/DesignPageTests.cs) to the Plot tests.
