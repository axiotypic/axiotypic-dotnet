// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>
/// Repeats the last season. A season of one period repeats the last value.
/// </summary>
/// <remarks>
/// The range treats each part of the season as a separate random walk: from one season to the next, it takes a step that
/// is normal with a mean of zero and variance s². Then k seasons ahead the error is the sum of k steps, with variance
/// k s². These are the ranges of the naive and seasonal naive methods in Hyndman and Athanasopoulos, Forecasting:
/// Principles and Practice, third edition, section 5.5, https://otexts.com/fpp3/prediction-intervals.html.
/// <para>
/// The estimate of s² is the mean of the squared past steps. No mean is estimated, so with n steps the error divided by
/// its standard error has a Student t distribution with n degrees of freedom. That is exact under the assumption, for
/// any n. The book uses the normal distribution, which is too narrow for a short history.
/// </para>
/// <para>
/// A change over a gap of g seasons is the sum of g steps, so its square divided by g has the mean s² too. Changes over
/// gaps that do not overlap are independent, so each still counts as one degree of freedom.
/// </para>
/// </remarks>
internal sealed class LastSeasonForecaster(string name, int season) : Forecaster(name)
{
    protected override ForecastModel FitCore(ReadOnlySpan<double> history)
    {
        List<(Scaled Change, int Seasons)> steps = [];
        for (var i = season; i < history.Length; i++)
        {
            if (double.IsNaN(history[i]))
            {
                continue;
            }

            // The last known value in the same part of an earlier season.
            var j = i - season;
            while (j >= 0 && double.IsNaN(history[j]))
            {
                j -= season;
            }

            if (j >= 0)
            {
                steps.Add((Subtract(history[i], history[j]), (i - j) / season));
            }
        }

        if (steps.Count == 0)
        {
            throw new ArgumentException(
                season == 1
                    ? "The history needs at least two known values, because the range comes from their changes."
                    : $"The history needs at least one change over a season of {season} periods, because the range "
                        + $"comes from those changes. That takes {season + 1L} periods or more, with known values.",
                nameof(history));
        }

        var last = new double[season];
        var gaps = new int[season];
        for (var part = 0; part < season; part++)
        {
            var row = history.Length - season + part;
            while (row >= 0 && double.IsNaN(history[row]))
            {
                row -= season;
                gaps[part]++;
            }

            last[part] = row >= 0
                ? history[row]
                : throw new ArgumentException(
                    $"Part {part + 1} of the season that follows the history has no known value in it.",
                    nameof(history));
        }

        return new Model(last, gaps, GetStandardDeviation(steps), steps.Count);
    }

    /// <summary>Subtracts two finite values, whose difference can be too large for a <see cref="double"/>.</summary>
    private static Scaled Subtract(double value, double earlier)
    {
        var change = value - earlier;

        // Halving loses nothing in values this large.
        return double.IsFinite(change) ? new Scaled(change, 0) : new Scaled((0.5 * value) - (0.5 * earlier), 1);
    }

    /// <summary>Gets the standard deviation of a step over one season from changes over one season or more.</summary>
    /// <remarks>
    /// The scale brings the largest change to between 1 and 2, so that squares neither overflow nor vanish. It must come
    /// from the changes. A large value that never changes would hide the changes of the others.
    /// </remarks>
    private static Scaled GetStandardDeviation(List<(Scaled Change, int Seasons)> steps)
    {
        var exponent = int.MinValue;
        foreach (var (change, _) in steps)
        {
            if (change.Value != 0.0)
            {
                exponent = Math.Max(exponent, change.Exponent + Math.ILogB(change.Value));
            }
        }

        if (exponent == int.MinValue)
        {
            return default;
        }

        var sum = 0.0;
        foreach (var (change, seasons) in steps)
        {
            var scaled = change.Restore(-exponent);
            sum += scaled * scaled / seasons;
        }

        return new Scaled(Math.Sqrt(sum / steps.Count), exponent);
    }

    /// <param name="last">The last known value of each part of the season, starting with the next period.</param>
    /// <param name="gaps">How many seasons before the last one each of those values is.</param>
    /// <param name="step">The standard deviation of a step.</param>
    /// <param name="steps">The number of past steps.</param>
    private sealed class Model(double[] last, int[] gaps, Scaled step, int steps) : ForecastModel
    {
        private readonly StudentTQuantile _quantile = new(steps);

        protected override Forecast ForecastCore(int horizon)
        {
            var season = last.Length;
            var periods = new ForecastValue[horizon];
            var points = new double[horizon];
            for (var i = 0; i < horizon; i++)
            {
                var part = i % season;
                points[i] = last[part];
                periods[i] = Create(points[i], gaps[part] + (i / season) + 1.0);
            }

            var variance = 0.0;
            for (var part = 0; part < Math.Min(season, horizon); part++)
            {
                // The number of periods in the forecast that belong to this part of the season.
                double count = ((horizon - 1 - part) / season) + 1;

                // A step before the first forecast period moves every one of them. The first step after that moves all of
                // them too, the next moves all but one, and so on. The squares 1 + 4 + ... + n² add up to
                // n(n + 1)(2n + 1) / 6. Different parts of the season share no steps, so their variances add up.
                variance += (count * count * gaps[part]) + (count * (count + 1.0) * ((2.0 * count) + 1.0) / 6.0);
            }

            return new Forecast(periods, Create(History.Sum(points), variance));
        }

        /// <param name="point">The forecast.</param>
        /// <param name="variance">The variance of its error, as a multiple of the variance of a step.</param>
        private ForecastValue Create(double point, double variance)
        {
            return double.IsFinite(point)
                ? ForecastValue.FromStudentT(point, step with { Value = step.Value * Math.Sqrt(variance) }, _quantile)
                : throw new OverflowException("The forecast is too large for a double.");
        }
    }
}
