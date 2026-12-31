// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Forecasting.StateSpace;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The state at the last row of a history, with fixed variances, and the forecasts that follow from it.</summary>
/// <remarks>The state and the variances are in the unit and from the origin of <paramref name="units"/>.</remarks>
internal sealed class StructuralModel(FilterState state, double logLikelihood, LocalLevelUnits units,
    StructuralVariances variances, bool hasSlope, double damping, int season) : ForecastModel
{
    internal double LogLikelihood { get; } = logLikelihood;

    protected override Forecast ForecastCore(int horizon)
    {
        var quantile = new StudentTQuantile(double.PositiveInfinity);
        var periods = new ForecastValue[horizon];
        var loading = new double[state.Mean.Length];
        var totalLoading = new double[loading.Length];

        // A change k periods before a future one moves it by these amounts, and moves the total up to it by the sums.
        var slope = 0.0;
        var slopeSum = 0.0;
        double level = 0, slopes = 0, seasons = 0;
        double totalLevel = 0, totalSlopes = 0, totalSeasons = 0;
        var damped = 1.0;
        Value? total = null;
        for (var ahead = 1; ahead <= horizon; ahead++)
        {
            var part = (ahead - 1) % season;
            level += variances.Level;
            slopes += variances.Slope * slope * slope;
            totalLevel += variances.Level * ahead * ahead;
            slopeSum += slope;
            totalSlopes += variances.Slope * slopeSum * slopeSum;
            if (season > 1)
            {
                // A change raises its own part of the season and lowers the next one by as much.
                seasons += part <= 1 ? variances.Season : 0;
                totalSeasons += part == 0 ? variances.Season : 0;
            }

            slope += damped;
            damped *= damping;
            SetLoading(loading, slope, part);
            for (var i = 0; i < loading.Length; i++)
            {
                totalLoading[i] += loading[i];
            }

            periods[ahead - 1] = CreateValue(loading, 1, level + slopes + seasons + variances.Measurement, quantile);
            if (ahead == horizon)
            {
                total = CreateValue(totalLoading, horizon,
                    totalLevel + totalSlopes + totalSeasons + horizon * variances.Measurement, quantile);
            }
        }

        return new Forecast(total!, periods);
    }

    private void SetLoading(double[] loading, double slope, int part)
    {
        Array.Clear(loading);
        loading[0] = 1;
        var effect = 1;
        if (hasSlope)
        {
            loading[1] = slope;
            effect = 2;
        }

        if (season > 1)
        {
            // The next period has the oldest effect, less the last change.
            loading[effect + season - 1 - part] = 1;
            loading[^1] = part == 0 ? -1 : 0;
        }
    }

    private Value CreateValue(double[] loading, int periods, double changes, StudentTQuantile quantile)
    {
        // The error of the state can cancel over a period, so round this sum once.
        var sum = new ExactProductSum();
        sum.AddProduct(changes, 1);
        var center = new ExactProductSum();
        center.AddProduct(units.Origin, periods);
        var covariance = state.Covariance;
        for (var i = 0; i < loading.Length; i++)
        {
            if (loading[i] == 0)
            {
                continue;
            }

            center.AddProduct(loading[i], state.Mean[i], units.Exponent);
            var row = new ExactProductSum();
            for (var j = 0; j < loading.Length; j++)
            {
                row.AddProduct(loading[j], covariance[i, j]);
            }

            // Rounding the product of two loadings can erase the variance left after cancellation.
            row.Multiply(loading[i]);
            sum.Add(row);
        }

        // Rounding the state covariance can leave a true zero slightly negative.
        var error = sum.Sign < 0 ? 0 : StandardError(sum, units.Exponent);
        var point = center.GetSum();
        if (!double.IsFinite(point) || !double.IsFinite(error))
        {
            throw new OverflowException("A forecast is too large for a double.");
        }

        return new Value(point, center, error, quantile);
    }

    // Center the range on the unrounded expectation, and round each end once.
    private sealed class Value(double point, ExactProductSum center, double error, StudentTQuantile quantile)
        : ForecastValue(point)
    {
        protected override (double Lower, double Upper) GetIntervalCore(double level)
        {
            var (value, exponent) = quantile.Get(level);
            return (End(-value, exponent), End(value, exponent));
        }

        private double End(double value, int exponent)
        {
            var sum = center;
            sum.AddProduct(value, error, exponent);
            return sum.GetSum();
        }
    }
}
