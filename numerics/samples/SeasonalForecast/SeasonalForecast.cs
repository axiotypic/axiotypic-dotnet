#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Forecasting/Axiotypic.Forecasting.csproj
#:include ../Income.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Forecasting;

// Repeat last year's monthly income. Use all five years to estimate the size of a typical change.
var method = Forecasters.LastSeason(season: 12);
var forecast = method.Fit(Income.Monthly).Forecast(horizon: 12);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"{"Month",-5} {"Forecast",9} {"Lower 90%",10} {"Upper 90%",10}"));
for (var i = 0; i < forecast.Horizon; i++)
{
    Print(CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(i + 1), forecast.Periods[i]);
}

// Some monthly errors cancel, so use the prediction interval for the total itself.
Print("Year", forecast.Total);

static void Print(string month, ForecastValue value)
{
    var (low, high) = value.GetInterval(0.90);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{month,-5} {value.Point,9:F0} {low,10:F0} {high,10:F0}"));
}
