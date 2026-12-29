#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Forecasting/Axiotypic.Statistics.Forecasting.csproj
#:include ../Income.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;
using Axiotypic.Statistics.Forecasting;

// At each starting point, fit the line to the past and predict the next 12 months.
var report = Backtest.Run(new StraightLine(), Income.Monthly, horizon: 12, origins: 24, season: 12);
Console.WriteLine(report);

sealed class StraightLine() : Forecaster("Straight line")
{
    protected override ForecastModel FitCore(ReadOnlySpan<double> history)
    {
        double[] months = [.. Enumerable.Range(0, history.Length).Select(i => (double)i)];
        var line = LinearRegression.Fit<double, double>(months, history);

        return new Model(line.Intercept, line.Slope, history.Length);
    }

    private sealed class Model(double intercept, double slope, int length) : ForecastModel
    {
        protected override Forecast ForecastCore(int horizon)
        {
            double[] points = [.. Enumerable.Range(length, horizon).Select(i => intercept + (slope * i))];

            return new Forecast(points.Select(ForecastValue.FromPoint), ForecastValue.FromPoint(points.Sum()));
        }
    }
}
