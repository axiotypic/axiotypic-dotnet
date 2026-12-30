// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Calls the C# library from F#, with the examples of its README. The C# tests cover the results.
module Axiotypic.Statistics.Forecasting.FSharp.Tests.ForecastingTests

open System
open System.Globalization
open System.IO
open Axiotypic.Content
open Axiotypic.Statistics.Forecasting
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Xunit

let private income = Series.Create([| for month in 0..59 -> 1000.0 + 5.0 * float month + float (month * 7 % 12) |])

[<Fact>]
let ``a forecast gives a value for each month and a range for the total`` () =
    let method = Forecasters.LastSeason(season = 12)
    let forecast = method.Fit(income).Forecast(horizon = 12)
    let total = forecast.Total
    let hasRange, struct (low, high) = total.TryGetInterval(0.90)

    Assert.Equal(income[48], forecast.Periods[0].Point)
    Assert.True hasRange
    Assert.Equal(total.GetInterval(0.90), struct (low, high))
    Assert.True(low < total.Point && total.Point < high)

[<Fact>]
let ``last season forecasts 11, 15 and 11 for a total of 37`` () =
    let forecast = Forecasters.LastSeason(2).Fit([| 10.0; 12.0; 11.0; 15.0 |]).Forecast(3)

    Assert.Equal(37.0, forecast.Total.Point)

[<Fact>]
let ``a forecast prints the total even when the page limits the periods`` () =
    let forecast = Forecasters.LastSeason(2).Fit([| 10.0; 12.0; 11.0; 15.0 |]).Forecast(3)
    let content = forecast.ToContent(ContentOptions(MaxRows = Nullable 1))
    let table = Assert.IsType<TableBlock>(Assert.Single content.Blocks)

    Assert.Equal(2, table.Rows.Length)
    let total = table.Rows[1]
    Assert.Equal("Total", total[0].Runs[0].Text)
    Assert.Equal("37", total[1].Runs[0].Text)
    Assert.Contains("90% prediction interval", sprintf "%O" forecast, StringComparison.Ordinal)
    Assert.Equal(TextContentWriter.Render forecast, forecast.ToString())

[<Fact>]
let ``a method can be fitted to a series, an array or a span`` () =
    let values = income.AsReadOnlySpan().ToArray()
    let total (model: ForecastModel) = model.Forecast(12).Total.Point
    let expected = Forecasters.LastValue().Fit income |> total

    Assert.Equal(expected, Forecasters.LastValue().Fit values |> total)
    Assert.Equal(expected, Forecasters.LastValue().Fit(ReadOnlySpan values) |> total)

/// Extends the change between the first and last values.
type private Drift() =
    inherit Forecaster("Drift")

    override _.FitCore history =
        let first, last, steps = history[0], history[history.Length - 1], history.Length - 1

        { new ForecastModel() with
            member _.ForecastCore horizon =
                let points = [ for ahead in 1..horizon -> last + float ahead * (last - first) / float steps ]
                Forecast(Seq.map ForecastValue.FromPoint points, ForecastValue.FromPoint(List.sum points))
        }

[<Fact>]
let ``a method written in F# can be tested on past data`` () =
    let report = Backtest.Run(Drift(), income, horizon = 12, origins = 24, season = 12)
    let totalError = report.LastSeason.Total.MeanAbsoluteError

    // Each month earns 60 more than the same month last year.
    Assert.Equal(720.0, totalError)
    Assert.Equal("Drift", report.Method.Name)
    Assert.Equal(2, report.SeparateOrigins)
    Assert.True report.BeatsSimpleForecasts
    Assert.Contains("Drift", report.ToString CultureInfo.InvariantCulture, StringComparison.Ordinal)

[<Fact>]
let ``a report can be part of a page`` () =
    let report = Backtest.Run(Drift(), income, horizon = 12, origins = 24, season = 12)
    let german = CultureInfo.GetCultureInfo "de-DE"
    use output = new StringWriter(NewLine = "\n")
    use page = new TextContentWriter(output, ContentOptions(FormatProvider = german))
    page.WriteHeading(1, "Income")
    page.Write report

    Assert.Equal("Income\n======\n\n" + report.ToString german, output.ToString())

    let tables = report.ToContent(ContentOptions.Default).Blocks |> Seq.filter (fun block -> block :? TableBlock)

    Assert.Equal(3, Seq.length tables)

[<Fact>]
let ``the local level keeps calendar gaps and forecasts the total`` () =
    let values = Series.Create([| 10.0; 12.0; 11.0; 13.0 |])
    let method =
        Forecasters.LocalLevel(
            levelVariance = 0.5,
            measurementVariance = 1.0,
            initialLevel = 10.0,
            initialVariance = 1.0
        )
    let forecast = method.Fit(values).Forecast(3)
    let hasRange, struct (low, high) = forecast.Total.TryGetInterval(0.9)
    Assert.Equal(36.0, forecast.Total.Point)
    Assert.True hasRange
    Assert.Equal(1.6448536269514722 * sqrt 14.5, (high - low) / 2.0, 1e-12)

    let diffuse = Forecasters.LocalLevel(levelVariance = 0.5, measurementVariance = 1.0)
    let gaps = Series.Create([| Double.NaN; 10.0; Double.NaN; Double.NaN; 14.0 |])
    Assert.Equal(90.0 / 7.0, diffuse.Fit(gaps).Forecast(1).Total.Point, 1e-12)
    let report = Backtest.Run(diffuse, income, horizon = 12, origins = 2, season = 12)
    Assert.Equal("Local level", report.Method.Name)

[<Fact>]
let ``an averaged level simulates whole years and answers questions about them`` () =
    let readings = Series.Create([| 52.0; 48.0; 55.0; 61.0; 57.0; Double.NaN; 63.0; 60.0; 66.0; 58.0; 64.0; 69.0 |])
    let model = Forecasters.LocalLevel().Fit readings
    let forecast = model.Forecast(horizon = 12, paths = 2_000, seed = 42UL)
    let hasRange, struct (low, high) = forecast.Total.TryGetInterval(level = 0.90)

    Assert.True model.IsStable
    Assert.True hasRange
    Assert.True(low < forecast.Total.Point && forecast.Total.Point < high)
    Assert.Equal(2_000, forecast.PathCount)

    let total path =
        let mutable sum = 0.0

        for value in forecast.GetPath path do
            sum <- sum + value

        sum

    Assert.Equal(total 7, forecast.PathTotals[7], 1e-9)

    let chance = forecast.PathTotals |> Seq.averageBy (fun total -> if total < 700.0 then 1.0 else 0.0)

    Assert.InRange(chance, 0.0, 1.0)
    Assert.Equal<float>(forecast.PathTotals, model.Forecast(12, 2_000, 42UL, maxDegreeOfParallelism = -1).PathTotals)

    let best = model.GetBestSetting()

    Assert.InRange(best.Gain, 0.0, 1.0)
    Assert.InRange(model.Average.Gain, 0.0, 1.0)
    Assert.Equal(12, best.Model.Forecast(12).Horizon)

[<Fact>]
let ``an averaged level can be fitted to an array and tested on past data`` () =
    let values = [| 5.0; 7.0; 6.0; 9.0; 8.0; 8.0; 11.0; 10.0; 9.0; 12.0 |]
    let method = Forecasters.LocalLevel()
    let report = Backtest.Run(method, Series.Create values, horizon = 2, origins = 2, season = 1)
    let first = method.Fit(values[..6]).Forecast(horizon = 2)

    Assert.Equal("Local level (averaged)", report.Method.Name)
    Assert.Equal(first.Total.Point, report.Method.Total.Predictions[0].Point)

[<Fact>]
let ``a damped trend and a season forecast a year from fixed variances`` () =
    let method =
        Forecasters.Structural(
            Trend.Damped,
            season = 12,
            levelVariance = 4.0,
            measurementVariance = 9.0,
            seasonVariance = 1.0,
            damping = 0.9
        )
    let forecast = method.Fit(income).Forecast(horizon = 12)
    let struct (low, high) = forecast.Total.GetInterval(level = 0.90)

    Assert.Equal("Level, damped trend and season (12)", method.Name)
    Assert.Equal(12, forecast.Horizon)
    Assert.True(low < forecast.Total.Point && forecast.Total.Point < high)

    let error = Assert.Throws<ArgumentException>(fun () -> method.Fit(Array.init 12 float) |> ignore)

    Assert.Contains("needs at least 13 known values", error.Message, StringComparison.Ordinal)

[<Fact>]
let ``an averaged trend and season simulate a year and say what to be careful about`` () =
    let readings = Series.Create([| for quarter in 0..19 -> 50.0 + 0.4 * float quarter + float (quarter * 7 % 11) |])
    let model = Forecasters.Structural(Trend.Damped, season = 4).Fit readings
    let forecast = model.Forecast(horizon = 4, paths = 500, seed = 42UL)
    let struct (low, high) = forecast.Total.GetInterval(level = 0.90)

    Assert.Equal(500, forecast.PathCount)
    Assert.True(low < forecast.Total.Point && forecast.Total.Point < high)
    Assert.Equal(model.Warnings, forecast.Warnings)
    Assert.Equal(model.IsStable, not (forecast.Warnings.HasFlag ForecastWarnings.AverageNotSettled))
    Assert.InRange(model.GetBestSetting().Damping, 0.8, 0.98)
