#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildForecasting.fsx"
#load "../ForecastingReferences.fsx"
#load "../Income.fs"

open System
open Axiotypic.Content
open Axiotypic.Statistics.Forecasting

// Repeat last year's monthly income. Use all five years to estimate the size of a typical change.
let method = Forecasters.LastSeason(season = 12)
let forecast = method.Fit(Income.monthly).Forecast(horizon = 12)
let months = [ "Jan"; "Feb"; "Mar"; "Apr"; "May"; "Jun"; "Jul"; "Aug"; "Sep"; "Oct"; "Nov"; "Dec" ]

let row period (value: ForecastValue) =
    let struct (low, high) = value.GetInterval(0.90)
    {| Period = period; Point = value.Point; Lower = low; Upper = high |}

let rows =
    [
        yield! Seq.map2 row months forecast.Periods
        // Some monthly errors cancel, so use the prediction interval for the total itself.
        row "Year" forecast.Total
    ]

do
    use page = new ConsoleContentWriter(Console.Out)
    page.WriteTable(
        rows,
        ContentColumn("Month", _.Period),
        ContentColumn("Forecast", _.Point, Format = "F0"),
        ContentColumn("Lower", _.Lower, Format = "F0"),
        ContentColumn("Upper", _.Upper, Format = "F0")
    )
    page.WriteLine "Lower and Upper are the limits of a 90% prediction interval."
