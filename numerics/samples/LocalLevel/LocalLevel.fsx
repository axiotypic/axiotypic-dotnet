#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../BuildForecasting.fsx"
#load "../ForecastingReferences.fsx"

open Axiotypic.Forecasting
open Axiotypic.Numerics

// Both the level and the error in each reading can change from month to month.
let readings = Series.Create([| 10.; 12.; 11.; 13. |])
let method =
    Forecasters.LocalLevel(levelVariance = 0.5, measurementVariance = 1., initialLevel = 10., initialVariance = 1.)
let forecast = method.Fit(readings).Forecast(horizon = 3)

let print period (value: ForecastValue) =
    let struct (low, high) = value.GetInterval(0.90)
    printfn "%-7s %.2f  90%% prediction interval [%.2f, %.2f]" period value.Point low high

for i in 0 .. forecast.Horizon - 1 do
    print $"Month {i + 1}" forecast.Periods[i]

print "Total" forecast.Total
