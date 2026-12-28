#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Forecasting/Axiotypic.Forecasting.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Forecasting;
using Axiotypic.Numerics;

// Both the level and the error in each reading can change from month to month.
var readings = Series.Create([10.0, 12, 11, 13]);
var method = Forecasters.LocalLevel(levelVariance: 0.5, measurementVariance: 1, initialLevel: 10, initialVariance: 1);
var forecast = method.Fit(readings).Forecast(horizon: 3);

for (var i = 0; i < forecast.Horizon; i++)
{
    Print(string.Create(CultureInfo.InvariantCulture, $"Month {i + 1}"), forecast.Periods[i]);
}

Print("Total", forecast.Total);

static void Print(string period, ForecastValue value)
{
    var (low, high) = value.GetInterval(0.90);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{period,-7} {value.Point:F2}  90% prediction interval [{low:F2}, {high:F2}]"));
}
