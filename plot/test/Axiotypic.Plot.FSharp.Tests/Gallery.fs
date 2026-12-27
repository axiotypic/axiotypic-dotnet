// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.Gallery

open System
open System.IO
open System.Numerics.Tensors
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic
open Axiotypic.Numerics
open Axiotypic.Numerics.Statistics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Axiotypic.Plot.Svg

let fit () =
    let x = [| 0; 1; 10 |]
    let y = [| 10.; -7.; 22. |]
    let domain = Range<int>(0, 10)
    let model = LinearRegression.Fit(ReadOnlySpan<int>(x), ReadOnlySpan<float>(y))
    Plots.points x y
    |> Panel.add (Mark.fittedLine model domain |> Mark.withTitle "Least squares")
    |> Panel.withX (Axis.linearBetween domain |> Axis.withTitle "Dose")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Response")
    |> Figure.single
    |> Figure.withTitle "Response by dose"

let stages () =
    let levels = CategorySet.CreateOrdered(ReadOnlySpan<int>([| 40; 10; 70 |]))
    let stages = Series.Create([| 70; 40; 70 |], "stage", levels)
    Plots.counts stages |> Figure.single |> Figure.withTitle "Responses by stage"

let histogram () =
    [| 0.; 1.; 1.; 2.; 4. |]
    |> Mark.histogram (Bins.edges [| 0.; 1.; 4. |]) HistogramScale.Density
    |> Panel.single
    |> Figure.single

let intervals () =
    Mark.rectangles [| 0; 1 |] [| 1; 3 |] [| -1; 0 |] [| 2; 1 |]
    |> Panel.single
    |> Panel.add (Mark.ruleX 2)
    |> Panel.add (Mark.ruleY 0)
    |> Figure.single

let precise () =
    Plots.line [| 9007199254740992L; 9007199254740993L |] [| 1M; 1.0000000000000001M |]
    |> Panel.withX (Axis.linear |> Axis.reverse)
    |> Figure.single

let gap () =
    let readings = Column.ofOptions [| Some 3.; None; Some 5. |]
    Plots.lineColumns (Column.ofArray [| 1; 2; 3 |]) readings |> Figure.single

let empty () =
    Plots.pointsColumns (Column.ofArray [| 1 |]) (Column.ofValueOptions [| (ValueNone: float voption) |])
    |> Figure.single

let measured () =
    MeasuredPlot.line [| 0.<s>; 1.<s> |] [| 1.<m>; 3.<m> |]
    |> MeasuredPlot.withTitles "Time (s)" "Distance (m)"
    |> MeasuredPlot.withYLimits 0.<m> 4.<m>
    |> MeasuredPlot.toPanel
    |> Figure.single

let frame () =
    let frame = DataFrame()
    frame.Add(Series<float>([| 2.; 4. |], name = "dose"))
    let view = ReadOnlyTensorSpan<float>([| 3.; 7.; 5.; 9. |], ReadOnlySpan [| 2n |], ReadOnlySpan [| 2n |])
    Plots.pointsColumns (Source.ofFrame frame |> Source.column<float> "dose") (Column.ofTensor &view) |> Figure.single

let shared () =
    let categories = [| "West"; "East" |]
    let points = Mark.pointsColumns (Column.ofArray categories) (Column.ofArray [| 1; 2 |])
    Mark.bars categories [| 2; 3 |]
    |> Mark.withTitle "Sales"
    |> Panel.single
    |> Panel.add (points |> Mark.withTitle "Sales")
    |> Panel.withX Axis.category
    |> Figure.single
    |> Figure.withTheme PlotTheme.Dark
    |> Figure.withDescription "Sales by region"

let write (figure: Figure) =
    use output = new MemoryStream()
    PlotSvg.Write(figure, output)
    output.ToArray()
