// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Forecasting;

/// <summary>A method that a function defines. The function gets the history and the number of periods ahead.</summary>
internal sealed class FunctionForecaster(string name, Func<double[], int, Forecast> forecast) : Forecaster(name)
{
    /// <summary>Extends the line that fits the history best.</summary>
    public static FunctionForecaster StraightLine { get; } = new(
        "Straight line",
        (history, horizon) =>
        {
            var (intercept, slope) = FitLine([.. Enumerable.Range(0, history.Length).Select(i => (double)i)], history);

            return Points(Enumerable.Range(history.Length, horizon).Select(i => intercept + (slope * i)));
        });

    public static (double Intercept, double Slope) FitLine(double[] x, double[] y)
    {
        var fit = LinearRegression.Fit<double, double>(x, y);

        return (fit.Intercept, fit.Slope);
    }

    /// <summary>Creates a forecast that has no ranges.</summary>
    public static Forecast Points(IEnumerable<double> points)
    {
        double[] values = [.. points];

        return new Forecast(values.Select(ForecastValue.FromPoint), ForecastValue.FromPoint(values.Sum()));
    }

    protected override ForecastModel FitCore(ReadOnlySpan<double> history) => new Model(history.ToArray(), forecast);

    private sealed class Model(double[] history, Func<double[], int, Forecast> forecast) : ForecastModel
    {
        protected override Forecast ForecastCore(int horizon) => forecast(history, horizon);
    }
}

internal static class RandomNumbers
{
    /// <summary>Draws independent values from the standard normal distribution.</summary>
    public static double[] Normal(Philox random, int count)
    {
        var values = new double[count];
        for (var i = 0; i < count; i++)
        {
            // Box and Muller. One minus a value below one is never zero.
            values[i] = Math.Sqrt(-2.0 * Math.Log(1.0 - random.NextDouble())) * Math.Cos(Math.Tau * random.NextDouble());
        }

        return values;
    }

    /// <summary>Adds up steps, so that each value is the sum of the steps so far.</summary>
    public static double[] Accumulate(double[] steps)
    {
        var sum = 0.0;

        return Array.ConvertAll(steps, step => sum += step);
    }
}
