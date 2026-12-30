// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Tests a forecasting method on past data.</summary>
public static class Backtest
{
    /// <summary>
    /// Forecasts from several starting points in the past, and compares each forecast with what happened next. The report
    /// puts two simple forecasts, <see cref="Forecasters.LastValue"/> and <see cref="Forecasters.LastSeason"/>, beside
    /// the method.
    /// </summary>
    /// <typeparam name="T">The type of the values. Each is converted to <see cref="double"/>, which can round it.</typeparam>
    /// <param name="method">The method to test.</param>
    /// <param name="series">The values in order of time, with one row for each period. NaN or NA marks a missing
    /// value.</param>
    /// <param name="horizon">The number of periods to forecast from each starting point.</param>
    /// <param name="origins">The number of starting points. The last one is <paramref name="horizon"/> periods before the
    /// end of the series, and each of the others is one period before the next.</param>
    /// <param name="season">The number of periods in a season: 12 for months, 4 for quarters. Use 1 for data with no
    /// season, such as yearly values. The two simple forecasts are then the same.</param>
    /// <param name="level">The probability that a range should hold the outcome.</param>
    /// <remarks>
    /// Each forecast uses only the values before its starting point. The two simple methods update their fits with
    /// each new row. The test fits any other method again at each starting point, from the earliest to the latest.
    /// If a custom method remembers data from a previous test, it may already know the outcomes. Use a new instance
    /// of such a method for each test.
    /// <para>
    /// A missing outcome is not scored, and neither is a total that includes one. An exception from the method ends the
    /// test.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="method"/> or <paramref name="series"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="horizon"/>, <paramref name="origins"/> or
    /// <paramref name="season"/> is less than one, or <paramref name="level"/> is not between 0 and 1.</exception>
    /// <exception cref="ArgumentException">The series holds an infinite value, is shorter than the season, the horizon and
    /// the number of starting points added together, has too few known values before the first starting point, or has no
    /// known value after it.</exception>
    /// <exception cref="OverflowException">A value or a forecast is too large for a <see cref="double"/>, or
    /// <paramref name="horizon"/> times <paramref name="origins"/> exceeds <see cref="Array.MaxLength"/>.</exception>
    public static BacktestReport Run<T>(
        Forecaster method, IReadOnlySeries<T> series, int horizon, int origins, int season, double level = 0.9)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(series);
        ArgumentOutOfRangeException.ThrowIfLessThan(horizon, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(origins, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(season, 1);
        StudentTInference.ValidateLevel(level);
        var needed = (long)season + horizon + origins;
        if (series.Length < needed)
        {
            // The first history needs one change over a season, so a season and one more period.
            throw new ArgumentException(
                $"The series has {series.Length} periods, and this test needs {needed}: a season of {season}, "
                    + $"{horizon} to forecast and {origins} starting points.",
                nameof(series));
        }

        // Each method keeps its single-period predictions in one array, grouped by periods ahead.
        if ((long)horizon * origins > Array.MaxLength)
        {
            throw new OverflowException("The overall score needs more predictions than one array can hold.");
        }

        var values = History.Read(series, nameof(series));
        var firstLength = values.Length - horizon - origins + 1;
        if (!values.AsSpan(firstLength).ContainsAnyExcept(double.NaN))
        {
            throw new ArgumentException("No value after the first starting point is known.", nameof(series));
        }

        Forecaster[] methods = [method, Forecasters.LastValue(), Forecasters.LastSeason(season)];

        // Each later history holds the first one, so if the simple forecasts can be fitted here, they always can.
        var simple = new LastSeasonForecaster.Model?[methods.Length];
        var first = values.AsSpan(0, firstLength);
        for (var m = 1; m < methods.Length; m++)
        {
            try
            {
                simple[m] = ((LastSeasonForecaster)methods[m]).Start(first);
            }
            catch (ArgumentException exception)
            {
                throw new ArgumentException(
                    $"The first starting point, after {firstLength} periods, has too few known values before it for "
                        + $"{methods[m].Name}. Use fewer starting points, or a series with fewer missing values.",
                    nameof(series),
                    exception);
            }
        }

        if (method is LastSeasonForecaster baseline)
        {
            simple[0] = baseline.Start(first);
        }

        var periods = new BacktestPrediction[methods.Length][];
        var totals = new BacktestPrediction[methods.Length][];
        for (var m = 0; m < methods.Length; m++)
        {
            periods[m] = new BacktestPrediction[horizon * origins];
            totals[m] = new BacktestPrediction[origins];
        }

        var changes = History.MeanAbsoluteChanges(values, firstLength, origins);
        for (var origin = 0; origin < origins; origin++)
        {
            var length = firstLength + origin;
            var history = values.AsSpan(0, length);
            var outcomes = values.AsSpan(length, horizon);
            var change = changes[origin];

            // NaN if any of them is missing.
            var outcomeOfTotal = History.Sum(outcomes);

            for (var m = 0; m < methods.Length; m++)
            {
                // Advance a simple forecast only when the new row belongs to its history. Always refit a custom
                // method, even if it returns a model obtained from one of the simple methods.
                if (origin > 0)
                {
                    simple[m]?.Append(history[^1]);
                }

                var forecast = (simple[m] ?? methods[m].Fit(history)).Forecast(horizon);
                for (var ahead = 0; ahead < horizon; ahead++)
                {
                    periods[m][(ahead * origins) + origin] =
                        Predict(length, ahead + 1, forecast.Periods[ahead], outcomes[ahead], change);
                }

                totals[m][origin] = Predict(length, horizon, forecast.Total, outcomeOfTotal, change);
            }
        }

        var results = new BacktestResult[methods.Length];
        for (var m = 0; m < methods.Length; m++)
        {
            results[m] = new BacktestResult(methods[m].Name, periods[m], totals[m]);
        }

        return new BacktestReport(horizon, origins, season, level, results[0], results[1], results[2]);

        BacktestPrediction Predict(int length, int ahead, ForecastValue value, double outcome, double change)
        {
            var (lower, upper) = value.GetInterval(level);

            return new BacktestPrediction
            {
                HistoryLength = length,
                PeriodsAhead = ahead,
                Point = value.Point,
                Lower = lower,
                Upper = upper,
                Outcome = outcome,
                PastChange = change,
            };
        }
    }
}
