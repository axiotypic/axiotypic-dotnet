#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Forecasting/Axiotypic.Statistics.Forecasting.csproj
#:include ../Income.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Forecasting;

// Repeat last year's monthly income. Use all five years to estimate the size of a typical change.
var method = Forecasters.LastSeason(season: 12);
var forecast = method.Fit(Income.Monthly).Forecast(horizon: 12);
string[] months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

// Some monthly errors cancel, so use the prediction interval for the total itself.
(string Period, ForecastValue Value)[] rows = [.. months.Zip(forecast.Periods), ("Year", forecast.Total)];

using var page = new ConsoleContentWriter(Console.Out);
page.WriteTable(rows,
    new("Month", row => row.Period),
    new("Forecast", row => row.Value.Point) { Format = "F0" },
    new("Lower", row => row.Value.GetInterval(0.90).Lower) { Format = "F0" },
    new("Upper", row => row.Value.GetInterval(0.90).Upper) { Format = "F0" });
page.WriteLine("Lower and Upper are the limits of a 90% prediction interval.");
