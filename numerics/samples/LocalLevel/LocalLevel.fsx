#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildForecasting.fsx"
#load "../ForecastingReferences.fsx"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Forecasting
open Axiotypic.DataFrames
open Axiotypic.Statistics

// Both the level and the error in each reading can change from month to month.
let readings = Series.Create([| 10.; 12.; 11.; 13. |])
let method =
    Forecasters.LocalLevel(levelVariance = 0.5, measurementVariance = 1., initialLevel = 10., initialVariance = 1.)
let forecast = method.Fit(readings).Forecast(horizon = 3)

let row period (value: ForecastValue) =
    let struct (low, high) = value.GetInterval(0.90)
    {| Period = period; Point = value.Point; Lower = low; Upper = high |}

let rows =
    [ yield! forecast.Periods |> Seq.mapi (fun i value -> row $"Month {i + 1}" value); row "Total" forecast.Total ]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(
        rows,
        ContentColumn("Period", _.Period),
        ContentColumn("Forecast", _.Point, Format = "F2"),
        ContentColumn("Lower", _.Lower, Format = "F2"),
        ContentColumn("Upper", _.Upper, Format = "F2")
    )
    page.WriteLine "Lower and Upper are the limits of a 90% prediction interval."
