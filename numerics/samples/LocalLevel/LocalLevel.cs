#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Forecasting/Axiotypic.Statistics.Forecasting.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Forecasting;

// Both the level and the error in each reading can change from month to month.
var readings = Series.Create([10.0, 12, 11, 13]);
var method = Forecasters.LocalLevel(levelVariance: 0.5, measurementVariance: 1, initialLevel: 10, initialVariance: 1);
var forecast = method.Fit(readings).Forecast(horizon: 3);

(string Period, ForecastValue Value)[] rows =
[
    .. forecast.Periods.Select((value, i) => ($"Month {i + 1}", value)),
    ("Total", forecast.Total),
];

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(rows,
    new("Period", row => row.Period),
    new("Forecast", row => row.Value.Point) { Format = "F2" },
    new("Lower", row => row.Value.GetInterval(0.90).Lower) { Format = "F2" },
    new("Upper", row => row.Value.GetInterval(0.90).Upper) { Format = "F2" });
page.WriteLine("Lower and Upper are the limits of a 90% prediction interval.");
