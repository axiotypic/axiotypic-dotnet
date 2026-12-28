#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildForecasting.fsx"
#load "../ForecastingReferences.fsx"
#load "../Income.fs"

open System.Globalization
open Axiotypic.Forecasting

// Repeat last year's monthly income. Use all five years to estimate the size of a typical change.
let method = Forecasters.LastSeason(season = 12)
let forecast = method.Fit(Income.monthly).Forecast(horizon = 12)

let print month (value: ForecastValue) =
    let struct (low, high) = value.GetInterval(0.90)
    printfn "%-5s %9.0f %10.0f %10.0f" month value.Point low high

printfn "Month  Forecast  Lower 90%%  Upper 90%%"
for i in 0 .. forecast.Horizon - 1 do
    print (CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(i + 1)) forecast.Periods[i]

// Some monthly errors cancel, so use the prediction interval for the total itself.
print "Year" forecast.Total
