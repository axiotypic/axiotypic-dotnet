// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.PreparationTests

open System
open Axiotypic
open Axiotypic.Statistics
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Xunit

let private x = [| 0; 1; 10 |]
let private y = [| 10.; -7.; 22. |]

// The fit rounds. Its answers for these observations are off by less than 5e-14.
let private tolerance = 1e-12
let private fit = LinearRegression.Fit(ReadOnlySpan<int>(x), ReadOnlySpan<float>(y))

[<Fact>]
let ``A fitted line ends where the fit says`` () =
    let prepared =
        Mark.fittedLine fit (Range<int>(0, 10)) |> Mark.withKey "fit" |> Panel.single |> Figure.single |> Figure.prepare

    match (Seq.exactlyOne prepared.Panels).Layers[0].Channels[1] with
    | :? PreparedColumn<float> as ends ->
        Assert.Equal(2, ends.Values.Values.Length)
        Assert.Equal(1., ends.Values.Values[0], tolerance)
        Assert.Equal(21., ends.Values.Values[1], tolerance)
    | other -> Assert.Fail $"Unexpected column {other}."

    let table =
        [
            for column in prepared.GetTable("fit").Columns ->
                match column with
                | :? PreparedColumn<float> as column -> column.Name, column.Values.Values[0]
                | other -> failwith $"Unexpected column {other}."
        ]

    Assert.Equal<(string * float) list>([ "intercept", fit.Intercept; "slope", fit.Slope ], table)
    Assert.Equal(1., fit.Intercept, tolerance)
    Assert.Equal(2., fit.Slope, tolerance)

[<Fact>]
let ``Read a slope and handle a missing statistic through the public API`` () =
    let line = Mark.fittedLine fit (Range<int>(0, 10)) |> Mark.withKey "fit"
    let prepared = Plots.points x y |> Panel.add line |> Figure.single |> Figure.prepare
    Assert.Equal(2., prepared.GetTable("fit").Values<float>("slope")[0], tolerance)
    for key in [ "layer-1"; "absent" ] do
        let found, table = prepared.TryGetTable key
        Assert.False found
        Assert.Null table

[<Fact>]
let ``List the tables of a grid and read a column only if its type matches`` () =
    let heights =
        [| 0.; 1.; 1.; 2.; 4. |]
        |> Mark.histogram (Bins.edges [| 0.; 1.; 4. |]) HistogramScale.Density
        |> Mark.withKey "sample"
        |> Panel.single

    let shapes = Mark.violin [| 1.; 2.; 3.; 4.; 5. |] |> Mark.withKey "sample" |> Panel.single
    let prepared = Figure.grid 1 3 [ Some heights; None; Some shapes ] |> Figure.prepare

    let found =
        [
            for entry in prepared.Tables ->
                string entry.PanelKey, entry.Key, entry.Table.RowCount, entry.Table.GetColumnType "density"
        ]

    Assert.Equal<(string * string * int * Type) list>(
        [ "panel-1", "sample", 2, typeof<float>; "panel-3", "sample", 1, typeof<DensityCurve> ],
        found
    )

    let densities =
        [
            for entry in prepared.Tables do
                match entry.Table.TryGetValues<float> "density" with
                | true, values -> yield! values
                | _ -> ()
        ]

    Assert.Equal<float list>([ 1. / 5.; 4. / 15. ], densities)

    let table = prepared.Tables[0].Table
    let present, absent = table.TryGetValues<float> "absent"
    Assert.False present
    Assert.False absent.IsDefault
    Assert.Empty absent

[<Fact>]
let ``Read the density of a histogram as numbers and that of a violin plot as curves`` () =
    let read layer = (layer |> Panel.single |> Figure.single |> Figure.prepare).GetTable "layer-1"
    let heights =
        [| 0.; 1.; 1.; 2.; 4. |] |> Mark.histogram (Bins.edges [| 0.; 1.; 4. |]) HistogramScale.Density |> read
    Assert.Equal<float>([ 1. / 5.; 4. / 15. ], heights.Values<float> "density")
    Assert.Equal<string>([ "0.2"; "4/15" ], heights.ExactValues "density")

    let routes = Array.append (Array.replicate 10 "North") (Array.replicate 3 "South")
    let violins = Mark.violinBy routes (Array.append [| 1. .. 10. |] [| 4.; 5.; 7. |]) |> read
    Assert.Equal<string>([ "density"; "points" ], violins.Values<string> "shape")
    Assert.Equal<float>([ 0.8; nan ], violins.Values<float> "width")
    let curves = violins.Values<DensityCurve> "density"
    Assert.Equal<bool list>([ false; true ], [ for curve in curves -> curve.Points.IsEmpty ])
    Assert.Equal<float>([ for curve in curves -> curve.Bandwidth ], violins.Values<float> "bandwidth")
    Assert.Throws<ArgumentException>(fun () -> violins.Values<float> "density" |> ignore) |> ignore
    Assert.Throws<ArgumentException>(fun () -> violins.ExactValues "density" |> ignore) |> ignore

[<Fact>]
let ``Both faults of a figure come back as values`` () =
    let figure =
        [
            Mark.pointsColumns (Column.ofArray x) (Column.ofArray [| "low"; "mid"; "high" |]) |> Mark.withKey "text"
            Mark.lineColumns (Column.ofArray x) (Column.ofArray [| 1.; infinity; 3. |])
        ]
        |> Panel.create
        |> Panel.withY Axis.linear
        |> Figure.single

    let read (diagnostic: PlotDiagnostic) =
        diagnostic.Code, diagnostic.Panel, diagnostic.Layer, diagnostic.Channel, Option.ofNullable diagnostic.Row

    let check (diagnostics: PlotDiagnostic seq) =
        let expected =
            [
                PlotDiagnosticCode.AxisTypeMismatch, "panel-1", "text", "y", None
                PlotDiagnosticCode.InvalidData, "panel-1", "layer-2", "y", Some 1
            ]

        let actual =
            [
                for diagnostic in diagnostics ->
                    let code, panel, layer, channel, row = read diagnostic
                    code, string panel, string layer, string channel, row
            ]

        Assert.Equal<(PlotDiagnosticCode * string * string * string * int option) list>(expected, actual)

    match Figure.tryPrepare figure with
    | Ok _ -> Assert.Fail "The figure has two faults."
    | Error diagnostics ->
        check diagnostics
        Assert.Contains("String", diagnostics[0].Message, StringComparison.Ordinal)

    check (Assert.Throws<PlotException>(fun () -> Figure.prepare figure |> ignore).Diagnostics)

[<Fact>]
let ``A figure with no fault gives the same result either way`` () =
    let figure = Plots.points x y |> Figure.single

    match Figure.tryPrepare figure with
    | Ok prepared ->
        let expected = Figure.prepare figure
        Assert.Equal(expected.Panels[0].X, prepared.Panels[0].X)
        Assert.Equal(expected.Panels[0].Y, prepared.Panels[0].Y)
    | Error diagnostics -> Assert.Fail $"There are {diagnostics.Length} faults."

[<Fact>]
let ``Decimals and large integers share an axis without rounding`` () =
    let large = 9007199254740993L

    let prepared =
        [
            Mark.pointsColumns (Column.ofArray [| 9007199254740992m |]) (Column.ofArray [| 1 |])
            Mark.pointsColumns (Column.ofArray [| large |]) (Column.ofArray [| 2 |])
        ]
        |> Panel.create
        |> Figure.single
        |> Figure.prepare

    match prepared.Panels[0].X.Domain with
    | Null -> Assert.Fail "The axis has values, so it needs limits."
    | NonNull domain ->
        // The range is one, so the margin is a twentieth.
        Assert.Equal("9007199254740991.95", string domain.Start)
        Assert.Equal("9007199254740993.05", string domain.End)
