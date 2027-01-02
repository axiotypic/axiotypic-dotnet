// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.Gallery

open System
open System.IO
open System.Numerics.Tensors
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic
open Axiotypic.Drawing
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.Distributions
open Axiotypic.Plot
open Axiotypic.Plot.FSharp

let equalUnits () =
    let east = Column.ofArray [| 0.; 3.; 11. |]
    let north = Column.ofArray [| 0.; 4.; -2. |]

    Plots.lineColumns east north
    |> Panel.add (Mark.pointsColumns east north)
    |> Panel.withX (Axis.linear |> Axis.withTitle "East (km)")
    |> Panel.withY (Axis.linear |> Axis.withTitle "North (km)")
    |> Panel.withEqualUnits true
    |> Figure.single
    |> Figure.withTitle "Two legs of a route"

let labeledPoints () =
    let number = [| 1..12 |]
    let energy = [| 13.60m; 24.59m; 5.39m; 9.32m; 8.30m; 11.26m; 14.53m; 13.62m; 17.42m; 21.56m; 5.14m; 7.65m |]
    let symbols: (string | null) array = [| "H"; "He"; "Li"; "Be"; "B"; "C"; "N"; "O"; "F"; "Ne"; "Na"; "Mg" |]

    Plots.points number energy
    |> Panel.add (
        Mark.text number energy symbols
        |> Mark.withTextPlacement TextPlacement.Above 12.
        |> Mark.withTextConnector TextConnector.Arrow
        |> Mark.withKey "symbols"
    )
    |> Panel.withX (Axis.linear |> Axis.withTitle "Atomic number")
    |> Panel.withY (Axis.linear |> Axis.withTitle "First ionization energy (eV)")
    |> Figure.single
    |> Figure.withTitle "Energy to remove an electron"

let grid () =
    let height =
        Mark.rangeY false [| 1; 2 |] [| 10; 20 |] [| 15; 25 |]
        |> Mark.withKey "limits"
        |> Panel.single
        |> Panel.withY (Axis.linear |> Axis.withTitle "Height (cm)")
    let mass =
        Mark.rangeY false [| 1; 2 |] [| 3; 4 |] [| 5; 6 |]
        |> Mark.withKey "limits"
        |> Panel.single
        |> Panel.withY (Axis.linear |> Axis.withTitle "Mass (g)")
    let time = Plots.line [| 1; 2 |] [| 7; 9 |] |> Panel.withY (Axis.linear |> Axis.withTitle "Time (s)")
    Figure.grid 2 2 [ Some height; Some mass; None; Some time ] |> Figure.withTitle "Measurements"

let sharedGrid () =
    let sensor x y =
        Mark.lineColumns (Column.ofArray x) (Column.ofArray y)
        |> Mark.withKey "sensor"
        |> Mark.withTitle "Temperature"
        |> Panel.single

    let first = sensor [| 0; 2 |] [| 12; 16 |]
    let second = sensor [| 1; 4 |] [| 10; 18 |]

    Figure.grid 1 2 [ Some first; Some second ]
    |> Figure.withSharedX AxisSharing.Grid
    |> Figure.withSharedY AxisSharing.Row
    |> Figure.withSharedLegend true

let coloredPoints () =
    let east = Column.ofArray [| 0; 1; 2; 3; 4; 5 |]
    let north = Column.ofArray [| 2; 4; 1; 3; 5; 2 |]
    let moisture = Column.ofOptions [| Some 12; Some 18; Some 25; None; Some 31; Some 44 |]

    Mark.pointsColumns east north
    |> Mark.withColorValuesColumn moisture
    |> Mark.withMarkerSize 12.
    |> Mark.withKey "samples"
    |> Panel.single
    |> Panel.withX (Axis.linear |> Axis.withTitle "East (m)")
    |> Panel.withY (Axis.linear |> Axis.withTitle "North (m)")
    |> Panel.withColorScale (
        ColorScale.lowToHighBetween (Range<int>(10, 40))
        |> ColorScale.withTitle "Moisture (%)"
        |> ColorScale.withMissingLabel "Not measured"
    )
    |> Figure.single
    |> Figure.withTitle "Soil moisture by position"

let sharedColors () =
    let residuals x y errors =
        Mark.points x y
        |> Mark.withColorValues errors
        |> Mark.withMarkerSize 12.
        |> Mark.withKey "residuals"
        |> Panel.single

    let first =
        residuals [| 1; 2; 3 |] [| 1; 3; 2 |] [| -10; 0; 10 |]
        |> Panel.withColorScale (ColorScale.around 0 |> ColorScale.withTitle "Residual (mm)")
    let second = residuals [| 1; 3 |] [| 2; 1 |] [| 0; 10 |]

    Figure.grid 1 2 [ Some first; Some second ] |> Figure.withSharedColorScale true

let utc () =
    let dates =
        [|
            DateTimeOffset(2024, 2, 1, 2, 0, 0, TimeSpan.FromHours 2.0)
            DateTimeOffset(2024, 3, 1, 0, 0, 0, TimeSpan.Zero)
            DateTimeOffset(2024, 3, 31, 20, 0, 0, TimeSpan.FromHours -4.0)
        |]
    let x = Axis.utc |> Axis.withTitle "Date" |> Axis.withUtcTicks dates |> Axis.withTickFormat TickFormat.Date
    Mark.rangeY false dates [| 1; 2; 3 |] [| 3; 4; 5 |]
    |> Mark.withKey "forecast"
    |> Panel.single
    |> Panel.withX x
    |> Figure.single

let groupedBars () =
    let days = [| "Mon"; "Tue"; "Wed" |]
    let morning = Mark.barsColumns (Column.ofArray days) (Column.ofArray [| 4; 2; 6 |]) |> Mark.withTitle "Morning"
    let evening = Mark.bars days [| 3; 5; 2 |] |> Mark.withTitle "Evening"
    Panel.create [ morning; evening ]
    |> Panel.withBarLayout BarLayout.Grouped
    |> Figure.single
    |> Figure.withTitle "Orders by shift"

let stackedBars () =
    let days = [| "Mon"; "Tue"; "Wed" |]
    let north = Mark.bars days [| 3; -2; 4 |] |> Mark.withTitle "North"
    let south = Mark.bars days [| 2; -4; -1 |] |> Mark.withTitle "South"
    Panel.create [ north; south ]
    |> Panel.withBarLayout BarLayout.Stacked
    |> Figure.single
    |> Figure.withTitle "Change in stock"

let step () =
    Plots.step StepPosition.End [| 0; 2; 5; 6 |] [| 8; 3; 12; 7 |] |> Figure.single |> Figure.withTitle "Units in stock"

let residuals () =
    let y =
        Axis.linearBetween (Range<int>(-12, 12))
        |> Axis.withTitle "Residual"
        |> Axis.withTickLabels [| -10; 0; 10 |] [| "−10"; "0"; "10" |]
        |> Axis.withGridLines true

    Plots.residuals [| 1.; 3.; 21. |] [| 9.; -10.; 1. |]
    |> Panel.withY y
    |> Figure.single
    |> Figure.withTitle "Residuals against fitted values"

let quantiles () =
    Mark.qqPlot NormalDistribution.Standard [| 1; 0; -1; 0 |]
    |> Mark.withKey "scores"
    |> Panel.single
    |> Panel.withX (Axis.linearBetween (Range<int>(-2, 2)) |> Axis.withTitle "Standard normal quantile")
    |> Panel.withY (Axis.linearBetween (Range<int>(-2, 2)) |> Axis.withTitle "Observed score")
    |> Figure.single
    |> Figure.withTitle "Normal quantile comparison"

let ecdf () =
    Mark.ecdf [| 4; 1; 2; 2; 4; 4 |]
    |> Mark.withKey "readings"
    |> Mark.withTitle "Readings"
    |> Panel.single
    |> Panel.withX (Axis.linearBetween (Range<int>(0, 5)) |> Axis.withTitle "Value")
    |> Panel.withY (
        Axis.linear |> Axis.withTitle "Cumulative probability" |> Axis.withTickFormat (TickFormat.Percent 0)
    )
    |> Figure.single
    |> Figure.withTitle "Observed values"

let nonlinear () =
    Mark.rangeY false [| 1; 10; 100 |] [| 0; 1; 4 |] [| 1; 4; 9 |]
    |> Mark.withKey "limits"
    |> Panel.single
    |> Panel.withX (Axis.log10 |> Axis.withTitle "Dose (mg)" |> Axis.withGridLines true)
    |> Panel.withY (Axis.squareRootBetween (Range<int>(0, 9)) |> Axis.withTitle "Count" |> Axis.withGridLines true)
    |> Figure.single

let minorTicks () =
    let dose =
        Axis.log10Between (Range<int>(1, 100))
        |> Axis.withTitle "Dose (mg)"
        |> Axis.withMinorTicks [| 2; 5; 20; 50 |]
        |> Axis.withGridLines true
        |> Axis.withMinorGridLines true

    let response =
        Axis.linearBetween (Range<int>(0, 50))
        |> Axis.withTitle "Response (%)"
        |> Axis.withMinorTicks [| 5; 15; 25; 35; 45 |]
        |> Axis.withGridLines true

    Plots.points [| 2; 20; 50 |] [| 12; 31; 46 |]
    |> Panel.withX dose
    |> Panel.withY response
    |> Figure.single
    |> Figure.withTitle "Response by dose"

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

let density () =
    let bins = Bins.edges [| 0; 1; 2; 3; 4 |]
    let bars =
        [| 0.5; 1.; 1.5; 1.75; 2.; 2.5; 2.75; 3.5 |]
        |> Mark.histogram bins HistogramScale.Density
        |> Mark.withTitle "Sample"
        |> Mark.withOpacity 0.5

    let model = TriangularDistribution(0., 2., 4.)
    let curve =
        Mark.functionCurve (Range<float>(0., 4.)) 9 model.Density |> Mark.withKey "model" |> Mark.withTitle "Model"

    Panel.create [ bars; curve ]
    |> Panel.withY (Axis.linear |> Axis.withTitle "Density")
    |> Figure.single
    |> Figure.withTitle "Observed and model densities"

let contours () =
    let observations = [| (-1., -1.); (0., 1.); (1., 0.) |]

    let square (value: float) = value * value

    // The root mean squared error of a line.
    let error slope intercept =
        observations |> Array.averageBy (fun (x, y) -> square (y - intercept - slope * x)) |> sqrt

    Mark.functionContoursAt [| 1.; 1.5; 2.; 2.5 |] (Range<float>(-2., 3.)) (Range<float>(-2., 2.)) 41 33 error
    |> Mark.withKey "error"
    |> Mark.withTitle "Error"
    |> Panel.single
    |> Panel.withX (Axis.linear |> Axis.withTitle "Slope")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Intercept")
    |> Figure.single
    |> Figure.withTitle "Error of a line by slope and intercept"

let surface () =
    let error slope intercept = sqrt (0.5 + 2. * (slope - 0.5) ** 2. / 3. + intercept * intercept)

    Plots.surfaceFunction (Range<float>(-2., 3.)) (Range<float>(-1.5, 1.5)) 51 31 error
    |> SurfacePanel.withX (Axis.linear |> Axis.withTitle "Slope")
    |> SurfacePanel.withY (Axis.linear |> Axis.withTitle "Intercept")
    |> SurfacePanel.withZ (Axis.linearBetween (Range<float>(0., 3.)) |> Axis.withTitle "Error")
    |> SurfacePanel.withView 30. 30.
    |> Figure.ofSurface
    |> Figure.withTitle "Error by slope and intercept"

let boxes () =
    let routes = [| "North"; "South"; "North"; "South"; "North"; "South"; "North"; "South"; "North" |]
    let minutes = [| 2; 3; 3; 5; 4; 7; 5; 9; 14 |]
    Plots.boxPlotBy routes minutes
    |> Panel.withY (Axis.linear |> Axis.withTitle "Wait (min)")
    |> Figure.single
    |> Figure.withTitle "Waiting times by route"

let heatMap () =
    // A row for each school and a column for each term. NaN marks a term without a test.
    let change = [| -1.; -0.25; 0.5; 0.; nan; 0.75; 0.25; 0.5; 1. |]
    let matrix = ReadOnlyTensorSpan<float>(change, ReadOnlySpan [| 3n; 3n |])

    Mark.heatMapOfMatrix [| "Autumn"; "Spring"; "Summer" |] [| "Ash Road"; "Bridge"; "Castle" |] &matrix
    |> Mark.withCellLabels TickFormat.Automatic
    |> Mark.withKey "change"
    |> Panel.single
    |> Panel.withX (Axis.category |> Axis.withTitle "Term")
    |> Panel.withY (Axis.category |> Axis.withTitle "School")
    |> Panel.withColorScale (
        ColorScale.around 0. |> ColorScale.withTitle "Change in score" |> ColorScale.withMissingLabel "No test"
    )
    |> Figure.single
    |> Figure.withTitle "Change in reading score by school and term"

let violins () =
    let north = [| 2; 3; 3; 4; 4; 4; 5; 5; 6; 7; 8; 14 |]
    let south = [| 3; 4; 6; 7; 8; 9; 9; 10; 10; 11; 12; 13 |]
    let west = [| 5; 6; 6 |]

    let routes =
        Array.concat
            [
                Array.replicate north.Length "North"
                Array.replicate south.Length "South"
                Array.replicate west.Length "West"
            ]

    // A wait cannot be negative.
    let options = ViolinOptions(Density = KernelDensityOptions(Lower = 0.))

    Mark.violinByWith options routes (Array.concat [ north; south; west ])
    |> Mark.withKey "waits"
    |> Panel.single
    |> Panel.withY (Axis.linearBetween (Range<int>(0, 20)) |> Axis.withTitle "Wait (min)")
    |> Figure.single
    |> Figure.withTitle "Distribution of waiting times by route"

let histogram () =
    [| 0.; 1.; 1.; 2.; 4. |]
    |> Mark.histogram (Bins.edges [| 0.; 1.; 4. |]) HistogramScale.Density
    |> Panel.single
    |> Figure.single

let countHistogram () =
    [| 0.5; 1.25; 1.5; 2. |]
    |> Mark.histogram (Bins.edges [| 0; 1; 2; 3 |]) HistogramScale.Count
    |> Panel.single
    |> Figure.single

let intervals () =
    Mark.rectangles [| 0; 1 |] [| 1; 3 |] [| -1; 0 |] [| 2; 1 |]
    |> Panel.single
    |> Panel.add (Mark.ruleX 2)
    |> Panel.add (Mark.ruleY 0)
    |> Figure.single

let ranges () =
    let levels = CategorySet.CreateOrdered(ReadOnlySpan<int>([| 40; 10; 70 |]))
    let stage = Column.FromSeries(Series.Create([| 10; 70; 40 |], "stage", levels))
    let lower = Column.ofArray [| 1; 2; 4 |]
    let upper = Column.ofArray [| 3; 2; 7 |]
    Mark.rangeXColumns true stage lower upper
    |> Mark.withKey "limits"
    |> Panel.single
    |> Panel.add (Mark.pointsColumns (Column.ofArray [| 2; 2; 5 |]) stage)
    |> Figure.single
    |> Figure.withTitle "Estimates by stage"

let area () =
    Plots.area 10 [| 0; 1; 2; 3 |] [| 8; 12; 13; 9 |] |> Figure.single |> Figure.withTitle "Values around the target"

let uncertainty () =
    let x = [| 0; 1; 2; 3 |]
    let interval = BandInterval(IntervalKind.MeanConfidence, 0.95, IntervalCoverage.Pointwise)
    let band =
        Mark.uncertaintyBand interval x [| 0; 3; 4; 5 |] [| 4; 5; 6; 9 |]
        |> Mark.withKey "limits"
        |> Mark.withOpacity 0.3

    let line = Mark.lineColumns (Column.ofArray x) (Column.ofArray [| 2; 4; 5; 7 |])
    Panel.create [ band; line ] |> Figure.single |> Figure.withTitle "Mean response with pointwise confidence limits"

let band () =
    let x = Column.ofArray [| 0; 1; 2; 3; 4 |]
    let lower = Column.ofOptions [| Some 1; Some 2; None; Some 2; Some 1 |]
    let upper = Column.ofArray [| 5; 6; 99; 6; 5 |]
    Mark.bandColumns x lower upper
    |> Mark.withKey "limits"
    |> Mark.withOpacity 0.5
    |> Panel.single
    |> Panel.add (Mark.lineColumns x (Column.ofArray [| 3; 4; 5; 4; 3 |]))
    |> Figure.single
    |> Figure.withTitle "Range over time"

let precise () =
    Plots.line [| 9007199254740992L; 9007199254740993L |] [| 1M; 1.0000000000000001M |]
    |> Panel.withX (Axis.linear |> Axis.reverse)
    |> Figure.single

let readPositions (layout: PlotLayout) =
    let panel = Seq.exactlyOne layout.Panels
    let area = panel.PlotArea

    match panel.X, panel.Y with
    | NonNull x, NonNull y ->
        let middle = y.FromPosition<decimal>((area.Y + area.Bottom) / 2.)
        struct (x.FromPosition<int64> area.X, x.FromPosition<int64> area.Right, middle)
    | _ -> failwith "Both axes have limits."

let gap () =
    let readings = Column.ofOptions [| Some 3.; None; Some 5. |]
    Plots.lineColumns (Column.ofArray [| 1; 2; 3 |]) readings |> Figure.single

let records () = [| 1., 3.; nan, 40.; 50., nan; 4., 6. |] |> Plots.pointsBy fst snd |> Figure.single

let unequal () = Plots.points [| 1; 2 |] [| 3 |]

let invalidData () =
    Plots.points [| "low"; "high" |] [| 1.; infinity |] |> Panel.withX Axis.linear |> Figure.single |> Figure.tryPrepare

let smallPage size style = gap () |> Figure.prepare |> Figure.tryLayout size style

let empty () =
    Plots.pointsColumns (Column.ofArray [| 1 |]) (Column.ofValueOptions [| (ValueNone: float voption) |])
    |> Figure.single

let measured limitsFirst =
    let line = MeasuredPlot.line [| 0.<s>; 1.<s> |] [| 1.<m>; 3.<m> |]
    let titles = MeasuredPlot.withTitles "Time (s)" "Distance (m)"
    let limits = MeasuredPlot.withYLimits 0.<m> 4.<m>
    let panel = if limitsFirst then line |> limits |> titles else line |> titles |> limits
    panel |> MeasuredPlot.toPanel |> Figure.single

let frame () =
    let frame = DataFrame()
    frame.Add(Series<float>([| 2.; 4. |], name = "dose"))
    let view = ReadOnlyTensorSpan<float>([| 3.; 7.; 5.; 9. |], ReadOnlySpan [| 2n |], ReadOnlySpan [| 2n |])
    Plots.pointsColumns (Source.ofFrame frame |> Source.column<float> "dose") (Column.ofTensor &view) |> Figure.single

let styled () =
    let day = Column.ofArray [| 1; 2; 3 |]

    let simulated =
        Mark.lineColumns day (Column.ofArray [| 2; 4; 3 |])
        |> Mark.withTitle "Simulated"
        |> Mark.withColor (Rgba32(0uy, 114uy, 178uy, 255uy))
        |> Mark.withOpacity 0.5
        |> Mark.withLineWidth 1.

    let observed =
        Mark.lineColumns day (Column.ofArray [| 1; 3; 5 |])
        |> Mark.withTitle "Observed"
        |> Mark.withColor (Rgba32(180uy, 60uy, 0uy, 255uy))
        |> Mark.withLineWidth 3.

    Panel.create [ simulated; observed ] |> Figure.single

let marked () =
    let day = Column.ofArray [| 1; 2; 3 |]
    let output = Column.ofArray [| 11; 15; 14 |]

    let tolerance =
        Mark.rectangles [| 1 |] [| 3 |] [| 10 |] [| 14 |]
        |> Mark.withTitle "Tolerance"
        |> Mark.withOpacity 0.3
        |> Mark.withFillPattern FillPattern.HorizontalLines

    let planned =
        Mark.lineColumns day (Column.ofArray [| 10; 12; 14 |])
        |> Mark.withTitle "Planned"
        |> Mark.withDashes LineDashes.LongDashed

    let measured = Mark.lineColumns day output |> Mark.withTitle "Measured" |> Mark.withDashes LineDashes.Solid

    let readings =
        Mark.pointsColumns day output
        |> Mark.withTitle "Measured"
        |> Mark.withMarker MarkerShape.Diamond
        |> Mark.withMarkerSize 10.

    Panel.create [ tolerance; planned; measured; readings ] |> Figure.single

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

/// Two translucent clouds of points with a line between them. The bitmap tests and the sample turn both clouds into images.
let clouds count =
    let dose = Array.init count (fun i -> 10. * float i / float (count - 1))

    let readings key color (noise: float -> float) =
        Mark.points dose (dose |> Array.mapi (fun i x -> 2. * x + noise (float i)))
        |> Mark.withKey key
        |> Mark.withColor color
        |> Mark.withOpacity 0.05

    let limit = Mark.ruleY 10. |> Mark.withKey "limit" |> Mark.withLineWidth 3.

    Panel.create
        [
            readings "morning" Colors.SteelBlue sin
            limit
            readings "evening" Colors.Maroon (fun i -> 1. + cos (2. * i))
        ]
    |> Panel.withX (Axis.linear |> Axis.withTitle "Dose")
    |> Panel.withY (Axis.linear |> Axis.withTitle "Response")

let dense () = clouds 20_000 |> Figure.single |> Figure.withTitle "Response by dose"

/// The views after a click, a zoom with a drag, a key and a new figure.
let viewSteps () =
    let samples = Mark.points [| 1.; nan; 3.; 4. |] [| 5.5; 6.; 7.25; 8. |] |> Mark.withKey "samples"

    let readings =
        Mark.histogram (Bins.edges [| 0.; 1.; 4. |]) HistogramScale.Count [| 0.; 1.; 1.; 2.; 4. |]
        |> Mark.withKey "readings"

    let figure = Panel.create [ samples; readings ] |> Figure.single
    let view = figure |> Figure.prepare |> View.create
    let layout = view.VisibleFigure.Layout(SizeD(640., 480.), Figure.DefaultTextStyle())

    let at (x: float) (y: float) =
        match layout.Panels[0].X, layout.Panels[0].Y with
        | NonNull across, NonNull up -> PointD(across.ToPosition x, up.ToPosition y)
        | _ -> invalidOp "The panel has no scales."

    let selected = view |> View.selectAt layout (at 3. 7.25)
    let moved = selected |> View.zoom layout (at 3. 7.25) 2. |> View.pan layout (at 3. 7.) (at 2. 7.)
    let next = moved |> View.apply ViewAction.SelectNextLayer

    let changed = next |> View.select None |> View.withFigure (figure |> Figure.withTitle "Changed" |> Figure.prepare)

    [| selected; moved; next; changed |]

let write (figure: Figure) =
    use output = new MemoryStream()
    figure.WriteSvg(output)
    output.ToArray()
