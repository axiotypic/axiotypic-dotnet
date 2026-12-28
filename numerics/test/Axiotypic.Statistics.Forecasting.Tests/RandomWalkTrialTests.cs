// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>
/// Repeats the trial in docs/forecasting-plan.md: 2,000 random walks whose steps have a standard deviation of 1, with a
/// straight line fitted to 60 months and used for the next 12.
/// </summary>
/// <remarks>
/// The trial reported errors of 2.06 for shuffled 5-fold validation, 3.96 for the line over the next 12 months and 2.59
/// for the last value. It recorded neither its seed nor its random numbers, so this cannot give the same digits. Each is
/// a root mean squared error over all series and months. Each error is a weighted sum of the steps, so for fixed folds
/// its variance is known. <c>simulations.py</c> takes the square root of the mean variance and estimates its standard
/// error for 2,000 series. The bounds are four standard errors, set before the first run.
/// </remarks>
public sealed class RandomWalkTrialTests
{
    private const int Runs = 2_000;
    private const int Months = 60;
    private const int Horizon = 12;

    [Fact]
    public void TheLastValueBeatsAStraightLineOnARandomWalk()
    {
        var shuffled = new double[Runs];
        var line = new double[Runs];
        var lastValue = new double[Runs];
        var scaledLine = new double[Runs];
        var scaledLastValue = new double[Runs];
        Parallel.For(0, Runs, run =>
        {
            var random = new Philox(234, (uint)run);
            var values = RandomNumbers.Accumulate(RandomNumbers.Normal(random, Months + Horizon));
            shuffled[run] = ShuffledFiveFold(values[..Months], random);
            var report = Backtest.Run(
                FunctionForecaster.StraightLine, Series.Create(values), Horizon, origins: 1, season: 12);
            line[run] = MeanSquaredError(report.Method);
            lastValue[run] = MeanSquaredError(report.LastValue);
            scaledLine[run] = report.Method.Overall.MeanAbsoluteScaledError;
            scaledLastValue[run] = report.LastValue.Overall.MeanAbsoluteScaledError;
        });

        AssertError("shuffledFiveFold", reported: 2.06, Math.Sqrt(shuffled.Average()));
        AssertError("straightLine", reported: 3.96, Math.Sqrt(line.Average()));
        AssertError("lastValue", reported: 2.59, Math.Sqrt(lastValue.Average()));
        Assert.True(scaledLastValue.Average() < scaledLine.Average());
    }

    [Fact]
    public void AReportOnOneLongRandomWalkRanksTheLastValueAboveTheLine()
    {
        // 240 starting points, so 20 forecast separate years.
        var values = RandomNumbers.Accumulate(RandomNumbers.Normal(new Philox(234), 60 + 240 + 11));
        var method = new FunctionForecaster(
            "Line through 60 months",
            (history, horizon) => FunctionForecaster.StraightLine.Fit(history.AsSpan(^60..)).Forecast(horizon));

        var report = Backtest.Run(method, Series.Create(values), Horizon, origins: 240, season: 12);

        Assert.Equal(20, report.SeparateOrigins);
        Assert.False(report.BeatsSimpleForecasts);
        Assert.False(report.BeatsSimpleForecastsOnTotal);
        Assert.True(report.LastValue.Overall.MeanAbsoluteError < report.Method.Overall.MeanAbsoluteError);
        Assert.True(report.LastValue.Overall.MeanAbsoluteScaledError < report.Method.Overall.MeanAbsoluteScaledError);
        Assert.True(report.LastValue.Total.MeanAbsoluteError < report.Method.Total.MeanAbsoluteError);
    }

    /// <summary>Checks this run, and the figure that the trial reported, against the expected value.</summary>
    private static void AssertError(string name, double reported, double actual)
    {
        var expected = ReferenceFile.Load("simulations.json").GetProperty("trial").GetProperty(name);
        var error = expected.GetProperty("error").GetDouble();
        var allowed = 4 * expected.GetProperty("standardError").GetDouble();

        Assert.Equal(error, actual, allowed);
        Assert.Equal(error, reported, allowed);
    }

    private static double MeanSquaredError(BacktestResult result) =>
        result.Overall.Predictions.Average(p => p.Error * p.Error);

    /// <summary>Gets the mean squared error of a line at the fifth of the months that each fit leaves out.</summary>
    private static double ShuffledFiveFold(double[] values, Philox random)
    {
        var order = Enumerable.Range(0, values.Length).ToArray();
        random.Shuffle(order.AsSpan());
        var sum = 0.0;
        for (var fold = 0; fold < 5; fold++)
        {
            var training = order.Where((_, i) => i % 5 != fold).ToArray();
            var (intercept, slope) = FunctionForecaster.FitLine(
                Array.ConvertAll(training, i => (double)i), Array.ConvertAll(training, i => values[i]));
            sum += order.Where((_, i) => i % 5 == fold).Sum(i => Math.Pow(values[i] - intercept - (slope * i), 2));
        }

        return sum / values.Length;
    }
}
