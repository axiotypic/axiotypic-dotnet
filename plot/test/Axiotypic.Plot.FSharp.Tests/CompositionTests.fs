// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.CompositionTests

open System
open System.Numerics.Tensors
open Axiotypic
open Axiotypic.DataFrames
open Axiotypic.Drawing
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Xunit

let private x = [| 0; 1; 10 |]
let private y = [| 10.; -7.; 22. |]
let private domain = Range<int>(0, 10)
let private fit = LinearRegression.Fit(ReadOnlySpan<int>(x), ReadOnlySpan<float>(y))
let private points = Mark.pointsColumns (Column.ofArray x) (Column.ofArray y)
let private line = Mark.fittedLine fit domain |> Mark.withKey "fit"

let private responsePlot () =
    Plots.points x y
    |> Panel.add line
    |> Panel.withX (Axis.linearBetween domain |> Axis.withTitle "Dose")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Response")
    |> Figure.single
    |> Figure.withTitle "Response by dose"

let private keys (panel: Panel) = [ for layer in panel.Layers -> string layer.Key ]

[<Fact>]
let ``UTC limits can mix instant types without resolving wall times`` () =
    let start = DateTimeOffset.UnixEpoch
    let finish = start.AddMilliseconds 1.
    let axis = Axis.utcBetween start.UtcDateTime (DateTime64 finish) |> Axis.reverse
    Assert.Equal(Axis.Utc(start, finish).Reverse(), axis)

    let wall = DateTime.SpecifyKind(start.UtcDateTime, DateTimeKind.Unspecified)
    Assert.Throws<ArgumentException>("start", (fun () -> Axis.utcBetween wall finish |> ignore)) |> ignore
    Assert.Throws<ArgumentException>("finish", (fun () -> Axis.utcBetween start wall |> ignore)) |> ignore
    Assert.Throws<ArgumentException>("finish", (fun () -> Axis.utcBetween finish start |> ignore)) |> ignore

[<Fact>]
let ``UTC ticks compare by instant and can return to automatic spacing`` () =
    let start = DateTimeOffset.UnixEpoch
    let finish = start.AddMilliseconds 1.
    let axis = Axis.utc |> Axis.withUtcTicks [| DateTime64 start; DateTime64 finish |]
    Assert.Equal(Axis.Utc().WithUtcTicks [| start.UtcDateTime; finish.UtcDateTime |], axis)
    Assert.Equal(Axis.utc, axis |> Axis.withAutomaticTicks)
    let named = Axis.utc |> Axis.withUtcTickLabels [| start; finish |] [| "start"; "end" |]
    Assert.Equal(Axis.Utc().WithUtcTicks([| start; finish |], [| "start"; "end" |]), named)

[<Fact>]
let ``Grid lines can be shown and hidden`` () =
    let lined = Axis.linear |> Axis.withGridLines true
    Assert.Equal(Axis.Linear().WithGridLines(), lined)
    Assert.NotEqual(Axis.linear, lined)
    Assert.Equal(Axis.Linear().WithGridLines(false), lined |> Axis.withGridLines false)

[<Fact>]
let ``Color scales equal those from C#`` () =
    Assert.Equal(ColorScale.LowToHigh(), ColorScale.lowToHigh)
    Assert.Equal(ColorScale.LowToHigh domain, ColorScale.lowToHighBetween domain)
    Assert.Equal(ColorScale.Around 5, ColorScale.around 5)
    Assert.Equal(ColorScale.Around(5, domain), ColorScale.aroundBetween 5 domain)
    Assert.Equal(
        ColorScale.LowToHigh().WithTitle("Water").WithMissingLabel "No reading",
        ColorScale.lowToHigh |> ColorScale.withTitle "Water" |> ColorScale.withMissingLabel "No reading"
    )

[<Fact>]
let ``Color values come from an array or a column`` () =
    let colored = points |> Mark.withColorValues y
    Assert.Equal(points.WithColorValues y, colored)
    Assert.Equal(colored, points |> Mark.withColorValuesColumn (Column.ofArray y))
    Assert.NotEqual(points, colored)
    Assert.Throws<ArgumentException>(fun () -> points |> Mark.withColorValues [| 1 |] |> ignore) |> ignore
    Assert.Throws<InvalidOperationException>(fun () -> line |> Mark.withColorValues y |> ignore) |> ignore

[<Fact>]
let ``A grid can share its color scale and restore separate ones`` () =
    let scale = ColorScale.around 0
    let colored = points |> Mark.withColorValues y |> Panel.single
    let panel = colored |> Panel.withColorScale scale
    Assert.Equal(colored.WithColorScale scale, panel)
    let grid = Figure.grid 1 2 [ Some panel; Some panel ]
    let shared = grid |> Figure.withSharedColorScale true
    Assert.Equal(grid.WithSharedColorScale(), shared)
    Assert.NotEqual(grid, shared)
    Assert.Equal(grid, shared |> Figure.withSharedColorScale false)

[<Fact>]
let ``Minor ticks and their lines can be set and cleared`` () =
    let ticked = Axis.linear |> Axis.withMinorTicks [| 1; 2 |]
    Assert.Equal(Axis.Linear().WithMinorTicks [| 1m; 2m |], ticked)
    Assert.NotEqual(Axis.linear, ticked)
    Assert.Equal(ticked, ticked |> Axis.withTicks [| 0; 3 |] |> Axis.withAutomaticTicks)
    Assert.Equal(Axis.linear, ticked |> Axis.withMinorTicks ([||]: int array))

    let lined = Axis.linear |> Axis.withMinorGridLines true
    Assert.Equal(Axis.Linear().WithMinorGridLines(), lined)
    Assert.NotEqual(Axis.linear |> Axis.withGridLines true, lined)
    Assert.Equal(Axis.Linear().WithMinorGridLines(false), lined |> Axis.withMinorGridLines false)

[<Fact>]
let ``Equal units can be set and cleared`` () =
    let panel = Plots.points [| 0; 10 |] [| 0; 2 |]
    let equal = panel |> Panel.withEqualUnits true
    Assert.Equal(panel.WithEqualUnits(), equal)
    Assert.NotEqual(panel, equal)
    Assert.Equal(panel, equal |> Panel.withEqualUnits false)

[<Fact>]
let ``A tick format can be set and cleared`` () =
    let percent = Axis.linear |> Axis.withTickFormat (TickFormat.Percent 1)
    Assert.Equal(Axis.Linear().WithTickFormat(TickFormat.Percent 1), percent)
    Assert.NotEqual(Axis.linear |> Axis.withTickFormat (TickFormat.Fixed 1), percent)
    Assert.Equal(Axis.linear, percent |> Axis.withTickFormat TickFormat.Automatic)
    let date = Axis.utc |> Axis.withTickFormat TickFormat.Date
    Assert.Equal(Axis.Utc().WithTickFormat TickFormat.Date, date)
    Assert.NotEqual(Axis.utc |> Axis.withTickFormat TickFormat.Time, date)

[<Fact>]
let ``A figure can sit on the page of an app and leave the legend to it`` () =
    let figure = responsePlot () |> Figure.withBackground Colors.Transparent |> Figure.withLegend false
    Assert.Equal(responsePlot().WithBackground(Colors.Transparent).WithLegend(false), figure)
    Assert.NotEqual(responsePlot () |> Figure.withLegend false, figure)
    Assert.NotEqual(responsePlot () |> Figure.withBackground Colors.Transparent, figure)
    Assert.Equal(responsePlot () |> Figure.withBackground Colors.Transparent, figure |> Figure.withLegend true)

[<Fact>]
let ``The short call equals the explicit composition`` () =
    let composed =
        [ points; line ]
        |> Panel.create
        |> Panel.withX (Axis.linearBetween domain |> Axis.withTitle "Dose")
        |> Panel.withY (Axis.linear |> Axis.withTitle "Response")
        |> Figure.single
        |> Figure.withTitle "Response by dose"

    // The = operator compares figures by what they draw.
    Assert.True((composed = responsePlot ()))
    Assert.False((composed = Figure.withTitle "Response" composed))
    Assert.False((composed = Figure.replaceLayer "fit" points composed))

[<Fact>]
let ``Every short call equals its explicit composition`` () =
    let x = [| 1.; 2.; 4. |]
    let y = [| 3.; 5.; 8. |]
    let columnX, columnY = Column.ofArray x, Column.ofArray y
    let seriesX, seriesY = Series<float>(x), Series<float>(y)
    let points = Mark.pointsColumns columnX columnY |> Panel.single
    let line = Mark.lineColumns columnX columnY |> Panel.single

    Assert.Equal(points, Plots.points x y)
    Assert.Equal(points, Plots.pointsColumns columnX columnY)
    Assert.Equal(points, Plots.pointsSeries seriesX seriesY)
    Assert.Equal(points, Array.map2 (fun x y -> DataPoint<float>(x, y)) x y |> Plots.ofPoints)
    Assert.Equal(points, Seq.zip x y |> Plots.pointsBy fst snd)
    Assert.Equal(line, Plots.line x y)
    Assert.Equal(line, Plots.lineColumns columnX columnY)
    Assert.Equal(line, Plots.lineSeries seriesX seriesY)
    Assert.Equal(line, Seq.zip x y |> Plots.lineBy fst snd)
    Assert.Equal(points, Seq.zip x y |> Mark.pointsBy fst snd |> Panel.single)
    Assert.Equal(line, Seq.zip x y |> Mark.lineBy fst snd |> Panel.single)
    Assert.NotEqual(line, points)

    // F# also finds each C# method from the types of the arguments.
    Assert.Equal(points, Plots.Points(x, y))
    Assert.Equal(points, Plots.Points(columnX, columnY))
    Assert.Equal(points, Plots.Points(seriesX, seriesY))
    Assert.Equal(line, Plots.Line(x, y))
    Assert.Equal(line, Plots.Line(columnX, columnY))
    Assert.Equal(line, Plots.Line(seriesX, seriesY))
    Assert.Equal(points, Plots.Points(Seq.zip x y, fst, snd))
    Assert.Equal(line, Plots.Line(Seq.zip x y, (fun (x, _) -> x), (fun (_, y) -> y)))
    Assert.Equal(points, Mark.Points(columnX, columnY) |> Panel.single)
    Assert.Equal(line, (columnX, columnY) |> Mark.Line |> Panel.single)

    // With several overloads, F# needs the types of the arguments before it can store a method as a function.
    let makePoints (x: Column<float>, y: Column<float>) = Mark.Points(x, y)
    let makeLine: Column<float> * Column<float> -> Layer = Mark.Line
    Assert.Equal(points, makePoints (columnX, columnY) |> Panel.single)
    Assert.Equal(line, makeLine (columnX, columnY) |> Panel.single)
    Assert.Equal(points, Mark.Points(Array.zip x y, fst, snd) |> Panel.single)
    Assert.Equal(line, Mark.Line(List.zip (List.ofArray x) (List.ofArray y), fst, snd) |> Panel.single)

[<Fact>]
let ``The same arrays make a panel and a layer`` () =
    let points, line =
        Mark.pointsColumns (Column.ofArray x) (Column.ofArray y), Mark.lineColumns (Column.ofArray x) (Column.ofArray y)
    let expected = Panel.create [ line; points ]

    Assert.Equal(expected, Plots.line x y |> Panel.add (Mark.points x y))
    Assert.Equal(expected, Plots.Line(x, y).Add(Mark.Points(x, y)))
    Assert.Equal(Plots.countsArray [| "A"; "A"; "B" |], Plots.Counts [| "A"; "A"; "B" |])
    Assert.Equal(Plots.counts (Series<int>(x)), Plots.countsArray x)

[<Fact>]
let ``A grid stops reading at the first excess cell`` () =
    let cells =
        seq {
            yield Some(Panel.single points)
            yield None
            failwith "The grid already has too many cells."
        }

    Assert.Throws<ArgumentException>("cells", (fun () -> Figure.grid 1 1 cells |> ignore)) |> ignore

[<Fact>]
let ``A grid checks its dimensions before reading any cells`` () =
    let cells = seq { yield failwith "The grid has no rows." }
    Assert.Throws<ArgumentOutOfRangeException>("rows", (fun () -> Figure.grid 0 1 cells |> ignore)) |> ignore

[<Fact>]
let ``The functions that make a span work with any number of layers`` () =
    Assert.Equal<string list>([ "layer-1" ], Panel.single points |> keys)
    Assert.Empty(Panel.create [] |> _.Layers)
    Assert.Equal(Panel.single points, Panel.create [| points |])
    Assert.Equal<string list>([ "layer-1"; "fit"; "layer-3" ], Panel.create [ points; line; points ] |> keys)

[<Fact>]
let ``The functions give the same figure as the C# methods`` () =
    let figure =
        Figure
            .Single(
                Plots
                    .Points(x, y)
                    .Add(Mark.FittedLine(fit, domain).WithKey "fit")
                    .WithX(Axis.Linear(domain).WithTitle "Dose")
                    .WithY(Axis.Linear().WithTitle "Response")
            )
            .WithTitle("Response by dose")

    Assert.Equal(figure, responsePlot ())

    // Each language changes the figure that the other made.
    Assert.Equal(responsePlot().ReplaceLayer("fit", points), figure |> Figure.replaceLayer "fit" points)
    Assert.Equal(responsePlot().WithTitle "New", figure |> Figure.withTitle "New")

[<Fact>]
let ``Each function passes its arguments to the C# method in the right order`` () =
    let positions, lower, upper = [| 1; 2; 3 |], [| 4.; 5.; 6. |], [| 7.; 8.; 9. |]
    let keys, values = [| "a"; "b"; "a" |], [| 1.; 3.; 2. |]
    let p, l, u = Column.ofArray positions, Column.ofArray lower, Column.ofArray upper
    let k, v = Column.ofArray keys, Column.ofArray values
    let omit = MissingValues.Omit
    let normal = NormalDistribution(0., 1.)
    let bins = Bins.edges [| 0.; 2.; 4. |]
    let positive = Range<int>(1, 100)

    let violins = ViolinOptions(Scale = ViolinScale.EqualWidth, Density = KernelDensityOptions(Lower = 0., Upper = 5.))

    for expected, actual in
        [
            Mark.Band(positions, lower, upper), Mark.band positions lower upper
            Mark.Band(p, l, u), Mark.bandColumns p l u
            Mark.RangeX(positions, lower, upper, true), Mark.rangeX true positions lower upper
            Mark.RangeX(p, l, u, true), Mark.rangeXColumns true p l u
            Mark.RangeY(positions, lower, upper, true), Mark.rangeY true positions lower upper
            Mark.RangeY(p, l, u, true), Mark.rangeYColumns true p l u
            Mark.Rectangles(lower, upper, values, positions |> Array.map float),
            Mark.rectangles lower upper values (positions |> Array.map float)
            Mark.Histogram(values, bins, HistogramScale.Density), Mark.histogram bins HistogramScale.Density values
            Mark.Histogram(v, bins, HistogramScale.Density, omit),
            Mark.histogramColumn bins HistogramScale.Density omit v
            Mark.Points(keys, values), Mark.points keys values
            Mark.Points(k, v), Mark.pointsColumns k v
            Mark.Line(keys, values), Mark.line keys values
            Mark.Line(k, v), Mark.lineColumns k v
            Mark.Counts keys, Mark.countsArray keys
            Mark.Counts(k, omit), Mark.countsColumn omit k
            Mark.Counts(k, omit), Mark.counts omit k
            Mark.Ecdf values, Mark.ecdf values
            Mark.Ecdf(v, omit), Mark.ecdfColumn omit v
            Mark.QqPlot(values, normal), Mark.qqPlot normal values
            Mark.QqPlot(v, normal, omit), Mark.qqPlotColumn normal omit v
            Mark.BoxPlot values, Mark.boxPlot values
            Mark.BoxPlot(v, omit), Mark.boxPlotColumn omit v
            Mark.BoxPlot(keys, values), Mark.boxPlotBy keys values
            Mark.BoxPlot(k, v, omit), Mark.boxPlotByColumns omit k v
            Mark.Violin values, Mark.violin values
            Mark.Violin(values, violins), Mark.violinWith violins values
            Mark.Violin(v, omit, violins), Mark.violinColumn violins omit v
            Mark.Violin(keys, values), Mark.violinBy keys values
            Mark.Violin(keys, values, violins), Mark.violinByWith violins keys values
            Mark.Violin(k, v, omit, violins), Mark.violinByColumns violins omit k v
        ] do
        Assert.Equal(expected, actual)

    for expected, actual in
        [
            Plots.Counts keys, Plots.countsArray keys
            Plots.Counts(k, omit), Plots.countsColumn omit k
            Plots.Bars(keys, values), Plots.bars keys values
            Plots.Bars(k, v), Plots.barsColumns k v
            Plots.Histogram(values, bins, HistogramScale.Density), Plots.histogram bins HistogramScale.Density values
            Plots.Histogram(v, bins, HistogramScale.Density, omit),
            Plots.histogramColumn bins HistogramScale.Density omit v
            Plots.Ecdf values, Plots.ecdf values
            Plots.Ecdf(v, omit), Plots.ecdfColumn omit v
            Plots.QqPlot(values, normal), Plots.qqPlot normal values
            Plots.QqPlot(v, normal, omit), Plots.qqPlotColumn normal omit v
            Plots.BoxPlot values, Plots.boxPlot values
            Plots.BoxPlot(v, omit), Plots.boxPlotColumn omit v
            Plots.BoxPlot(keys, values), Plots.boxPlotBy keys values
            Plots.BoxPlot(k, v, omit), Plots.boxPlotByColumns omit k v
            Plots.Violin values, Plots.violin values
            Plots.Violin(values, violins), Plots.violinWith violins values
            Plots.Violin(v, omit, violins), Plots.violinColumn violins omit v
            Plots.Violin(keys, values), Plots.violinBy keys values
            Plots.Violin(keys, values, violins), Plots.violinByWith violins keys values
            Plots.Violin(k, v, omit, violins), Plots.violinByColumns violins omit k v
        ] do
        Assert.Equal(expected, actual)

    Assert.Equal(Axis.Log10 positive, Axis.log10Between positive)
    Assert.Equal(Axis.SquareRoot(), Axis.squareRoot)
    Assert.Equal(Axis.SquareRoot positive, Axis.squareRootBetween positive)

    let grid = Figure.grid 1 2 [ Some(Panel.single line); Some(Panel.single line) ]
    Assert.Equal(grid.ReplaceLayer("panel-2", "fit", points), Figure.replaceLayerIn "panel-2" "fit" points grid)

[<Fact>]
let ``Replacing a layer leaves the first figure unchanged`` () =
    let first = responsePlot ()
    let second = first |> Figure.replaceLayer "fit" (points |> Mark.withTitle "Observations")

    Assert.Equal(responsePlot (), first)
    Assert.NotEqual(first, second)
    Assert.Equal<string list>([ "layer-1"; "fit" ], keys second.Panels[0])
    Assert.Same(first.Panels[0].Layers[0], second.Panels[0].Layers[0])

    // A layer's own key replaces the earlier one.
    let named = Plots.points x y |> Panel.replaceLayer "layer-1" (points |> Mark.withKey "observations")
    Assert.Equal<string list>([ "observations" ], keys named)

[<Fact>]
let ``A key used twice is reported by the call that repeats it`` () =
    let created = Assert.Throws<ArgumentException>("layers", (fun () -> Panel.create [ line; line ] |> ignore))
    let added = Assert.Throws<ArgumentException>("layer", (fun () -> Panel.single line |> Panel.add line |> ignore))

    Assert.StartsWith("Layers 1 and 2 both have the key 'fit'.", created.Message)
    Assert.StartsWith("Layers 1 and 2 both have the key 'fit'.", added.Message)

[<Fact>]
let ``Different lengths are rejected`` () =
    let message = "The columns need the same length, but x has 3 values and y has 1."

    let check (call: unit -> Panel) =
        Assert.StartsWith(message, Assert.Throws<ArgumentException>("y", (fun () -> call () |> ignore)).Message)

    check (fun () -> Plots.points x [| 1 |])
    check (fun () -> Plots.line x [| 1 |])
    check (fun () -> Plots.lineSeries (Series<int>(x)) (Series<int>([| 1 |])))
    check (fun () -> Plots.pointsColumns (Column.ofArray x) (Column.ofArray [| 1 |]))
    check (fun () -> Plots.pointsSeries (Series<int>(x)) (Series<int>([| 1 |])))
    check (fun () -> Plots.lineColumns (Column.ofArray x) (Column.ofArray [| 1 |]))

[<Fact>]
let ``A missing sequence or selector is rejected even when there are no rows`` () =
    let missing = Unchecked.defaultof<int -> int>

    let check (create: (int -> int) -> (int -> int) -> int seq -> 'T) =
        Assert.Throws<ArgumentNullException>("x", (fun () -> create missing id Seq.empty |> ignore)) |> ignore
        Assert.Throws<ArgumentNullException>("y", (fun () -> create id missing Seq.empty |> ignore)) |> ignore
        Assert.Throws<ArgumentNullException>("rows", (fun () -> create id id Unchecked.defaultof<int seq> |> ignore))
        |> ignore

    check Plots.pointsBy
    check Plots.lineBy
    check Mark.pointsBy
    check Mark.lineBy

[<Fact>]
let ``An exception from a selector stops the read and reaches the caller`` () =
    let check (create: (int -> int) -> (int -> int) -> int seq -> 'T) =
        let reads = ref 0

        let rows =
            seq {
                for row in 1..3 do
                    reads.Value <- reads.Value + 1
                    row
            }

        let error = InvalidOperationException "The second record is wrong."
        let select row = if row = 2 then raise error else row
        Assert.Same(error, Assert.Throws<InvalidOperationException>(fun () -> create id select rows |> ignore))
        Assert.Equal(2, reads.Value)

    check Plots.pointsBy
    check Plots.lineBy
    check Mark.pointsBy
    check Mark.lineBy

[<Fact>]
let ``Contours of a tensor and of a function are the layers that C# makes`` () =
    let x, y = [| 0.; 1.; 2. |], [| 0.; 1. |]
    let f x y = x + 10. * y
    let across, up = Range<float>(0., 2.), Range<float>(0., 1.)
    let values = ReadOnlyTensorSpan<float>([| 0.; 1.; 2.; 10.; 11.; 12. |], ReadOnlySpan [| 2n; 3n |])

    Assert.Equal(Mark.Contours(x, y, &values), Mark.contours x y &values)
    Assert.Equal(Mark.Contours(x, y, &values, [| 5.; 7. |]), Mark.contoursAt [| 5.; 7. |] x y &values)
    Assert.Equal(Mark.Contours(x, y, &values), Mark.functionContours across up 3 2 f)
    Assert.Equal(Mark.Contours(x, y, &values, [| 5.; 7. |]), Mark.functionContoursAt [| 5.; 7. |] across up 3 2 f)

[<Fact>]
let ``Contours reject a missing function and missing levels`` () =
    let unit = Range<float>(0., 1.)
    let noLevels, noFunction = Unchecked.defaultof<float array>, Unchecked.defaultof<float -> float -> float>

    let check (name: string) (call: unit -> Layer) =
        Assert.Throws<ArgumentNullException>(name, (fun () -> call () |> ignore)) |> ignore

    // In C#, null levels ask Plot to choose them. In F#, that is another function.
    check "levels" (fun () ->
        let values = ReadOnlyTensorSpan<float>([| 0.; 1.; 2.; 3. |], ReadOnlySpan [| 2n; 2n |])
        Mark.contoursAt noLevels [| 0.; 1. |] [| 0.; 1. |] &values)

    check "levels" (fun () -> Mark.functionContoursAt noLevels unit unit 2 2 (+))
    check "f" (fun () -> Mark.functionContoursAt [| 1. |] unit unit 2 2 noFunction)
    check "f" (fun () -> Mark.functionContours unit unit 2 2 noFunction)

[<Fact>]
let ``Surfaces of a tensor and of a function are the ones that C# makes`` () =
    let x, y = [| 0.; 1.; 2. |], [| 0.; 1. |]
    let f x y = x + 10. * y
    let values = ReadOnlyTensorSpan<float>([| 0.; 1.; 2.; 10.; 11.; 12. |], ReadOnlySpan [| 2n; 3n |])
    let expected = Plots.Surface(x, y, &values)

    Assert.Equal(expected, Plots.surface x y &values)
    Assert.Equal(expected, Plots.surfaceFunction (Range<float>(0., 2.)) (Range<float>(0., 1.)) 3 2 f)
    Assert.Equal(Figure.Single expected, Figure.ofSurface expected)

    let axis = Axis.linear |> Axis.withTitle "Title"
    let color = Axiotypic.Drawing.Rgba32.FromRgb(1uy, 2uy, 3uy)
    Assert.Equal(expected.WithX axis, expected |> SurfacePanel.withX axis)
    Assert.Equal(expected.WithY axis, expected |> SurfacePanel.withY axis)
    Assert.Equal(expected.WithZ axis, expected |> SurfacePanel.withZ axis)
    Assert.Equal(expected.WithView(10., 20.), expected |> SurfacePanel.withView 10. 20.)
    Assert.Equal(expected.WithColor color, expected |> SurfacePanel.withColor color)

    let noFunction = Unchecked.defaultof<float -> float -> float>
    let unit = Range<float>(0., 1.)

    Assert.Throws<ArgumentNullException>("f", (fun () -> Plots.surfaceFunction unit unit 2 2 noFunction |> ignore))
    |> ignore

[<Fact>]
let ``A missing argument is rejected`` () =
    let check (name: string) (call: unit -> 'T) =
        Assert.Throws<ArgumentNullException>(name, (fun () -> call () |> ignore)) |> ignore

    check "layers" (fun () -> Panel.create Unchecked.defaultof<Layer list>)
    check "layer" (fun () -> Panel.single Unchecked.defaultof<Layer>)
    check "layer" (fun () -> Panel.single points |> Panel.add Unchecked.defaultof<Layer>)
    check "x" (fun () -> Plots.points Unchecked.defaultof<int array> y)
    check "panel" (fun () -> Figure.single Unchecked.defaultof<Panel>)

    Assert.Throws<ArgumentException>("layers", (fun () -> Panel.create [ Unchecked.defaultof<Layer> ] |> ignore))
    |> ignore

[<Fact>]
let ``Text takes arrays or columns and leaves out an absent label`` () =
    let x, y = [| 1; 2; 3 |], [| 3.; 5.; 4. |]
    let names = Mark.text x y [| "North"; null; "South" |]
    let absent = Column.ofMasked [| true; false; true |] [| "North"; ""; "South" |]
    let columns = Mark.textColumns (Column.ofArray x) (Column.ofArray y) absent
    let table (layer: Layer) =
        (layer |> Mark.withKey "names" |> Panel.single |> Figure.single |> Figure.prepare).GetTable "names"

    for layer in [ names; columns ] do
        Assert.Equal<string>([ "North"; "South" ], (table layer).Values<string> "label")
        Assert.Equal<int>([ 1 ], (table layer).OmittedRows)

    let placed = names |> Mark.withTextPlacement TextPlacement.Right 8.
    Assert.Equal(names.WithTextPlacement(TextPlacement.Right, 8.), placed)
    Assert.NotEqual(names, placed)

    Assert.Throws<ArgumentOutOfRangeException>(
        "distance",
        (fun () -> names |> Mark.withTextPlacement TextPlacement.Left -1. |> ignore)
    )
    |> ignore

    Assert.Throws<ArgumentException>("labels", (fun () -> Mark.text x y [| "North" |] |> ignore)) |> ignore

[<Fact>]
let ``Each form of a heat map matches the call in C#`` () =
    let terms, schools, change = [| "Spring"; "Summer" |], [| "Ash"; "Bridge" |], [| 1.; 2.; 3.; nan |]
    let x, y = [| "Spring"; "Summer"; "Spring" |], [| "Ash"; "Ash"; "Bridge" |]
    let values = Column.ofOptions [| Some 1; None; Some 3 |]
    let matrix = ReadOnlyTensorSpan<float>(change, ReadOnlySpan [| 2n; 2n |])

    Assert.Equal(Mark.HeatMap(terms, schools, &matrix), Mark.heatMapOfMatrix terms schools &matrix)
    Assert.Equal(Plots.HeatMap(terms, schools, &matrix), Plots.heatMapOfMatrix terms schools &matrix)

    let rows = Mark.heatMap x y [| 1; 2; 3 |]
    Assert.Equal(Mark.HeatMap(x, y, [| 1; 2; 3 |]), rows)
    Assert.Equal(Panel.single rows, Plots.heatMap x y [| 1; 2; 3 |])

    let columns = Mark.heatMapColumns (Column.ofArray x) (Column.ofArray y) values
    Assert.Equal(Mark.HeatMap(Column.ofArray x, Column.ofArray y, values), columns)
    Assert.Equal(Panel.single columns, Plots.heatMapColumns (Column.ofArray x) (Column.ofArray y) values)
    Assert.NotEqual(rows, columns)

    let percent = TickFormat.Percent 0
    Assert.Equal(rows.WithCellLabels percent, rows |> Mark.withCellLabels percent)
    Assert.NotEqual(rows, rows |> Mark.withCellLabels percent)

// A property of a C# type gives null where F# has an option.
let private addGridLines (panel: Panel) =
    match panel.X with
    | null -> panel
    | axis -> panel |> Panel.withX (axis |> Axis.withGridLines true)

[<Fact>]
let ``A helper can change one setting of an axis and keep the others`` () =
    let axis =
        Axis.log10Between (Range<int>(1, 1000))
        |> Axis.withTickLabels [| 1; 30; 1000 |] [| "low"; "middle"; "high" |]
        |> Axis.withTitle "Dose"
        |> Axis.reverse

    let plain = Plots.points [| 1; 10; 100 |] y
    let panel = plain |> Panel.withX axis
    let updated = addGridLines panel
    Assert.Equal(plain |> Panel.withX (axis |> Axis.withGridLines true), updated)
    Assert.Same(axis, panel.X)
    Assert.Equal(None, Option.ofNullable axis.HasGridLines)

    let result = updated.X |> Option.ofObj |> Option.get
    Assert.Equal(AxisKind.Log10, result.Kind)
    Assert.Equal("Dose", result.Title)
    Assert.True result.IsReversed
    Assert.Equal(Some true, Option.ofNullable result.HasGridLines)
    Assert.Equal(None, Option.ofNullable result.HasMinorGridLines)
    Assert.False result.Margin.HasValue

    // Plot chooses the axis of this panel, so there is none to change.
    Assert.Same(plain, addGridLines plain)

[<Fact>]
let ``Settings can be read beside the functions that change them`` () =
    let layer = points |> Mark.withTitle "Observed" |> Mark.withOpacity 1.
    Assert.Equal(LayerKind.Points, layer.Kind)
    Assert.Equal("Observed", layer.Title)
    Assert.Equal(Some 1., Option.ofNullable layer.Opacity)
    Assert.Equal(None, Option.ofNullable points.Opacity)
    Assert.Equal(None, Option.ofNullable layer.Marker)
    Assert.Equal(Some MarkerShape.Disc, Option.ofNullable (layer |> Mark.withMarker MarkerShape.Disc).Marker)

    let panel = Panel.single layer |> Panel.withBarLayout BarLayout.Grouped
    Assert.Equal(BarLayout.Grouped, panel.BarLayout)

    let figure =
        Figure.grid 1 2 [ Some panel; Some panel ]
        |> Figure.withSharedY AxisSharing.Row
        |> Figure.withSharedLegend true
        |> Figure.withTitle "Doses"
        |> Figure.withTheme PlotTheme.Dark

    Assert.Equal("Doses", figure.Title)
    Assert.Equal(None, Option.ofObj figure.Description)
    Assert.Equal(PlotTheme.Dark, figure.Theme)
    Assert.Equal((AxisSharing.Independent, AxisSharing.Row), (figure.SharedX, figure.SharedY))
    Assert.Equal((true, false), (figure.HasSharedLegend, figure.HasSharedColorScale))

    let column = Column.ofOptions [| Some 1; None; Some 3 |]
    Assert.Equal<bool list>([ true; false; true ], [ for row in 0 .. column.Length - 1 -> column.IsValid row ])
    Assert.Equal(None, Option.ofObj column.Name)
