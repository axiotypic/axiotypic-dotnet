// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The filtered state at the last calendar row, with fixed process and measurement variances.</summary>
internal sealed class LocalLevelModel(LocalLevelMean mean, Scaled variance, double logLikelihood,
    double levelVariance, double measurementVariance) : ForecastModel
{
    internal double Level => mean.Evaluate(1);
    internal double Variance => variance.Restore();
    internal double LogLikelihood { get; } = logLikelihood;

    internal double PeriodVariance(int ahead) => ErrorVariance(ahead, total: false).GetSum();

    internal double TotalVariance(int horizon) => ErrorVariance(horizon, total: true).GetSum();

    // The terminal level affects every period. Each future change affects one
    // fewer period than the last. Scale before rounding the variance or its root.
    private ExactProductSum ErrorVariance(double count, bool total)
    {
        var sum = new ExactProductSum();
        sum.AddProduct(total ? count * count : 1, variance.Value, variance.Exponent);
        sum.AddProduct(total ? count * (count + 1) * (2 * count + 1) / 6 : count, levelVariance);
        sum.AddProduct(total ? count : 1, measurementVariance);
        return sum;
    }

    protected override Forecast ForecastCore(int horizon)
    {
        var total = mean.Evaluate(horizon);
        if (!double.IsFinite(total))
        {
            throw new OverflowException("The forecast total is too large for a double.");
        }

        var quantile = new StudentTQuantile(double.PositiveInfinity);
        var point = Level;
        var periods = new ForecastValue[horizon];
        for (var i = 0; i < horizon; i++)
        {
            var error = StandardError(ErrorVariance(i + 1, total: false));
            periods[i] = new Value(point, this, 1, error, quantile);
        }

        var totalError = StandardError(ErrorVariance(horizon, total: true));
        return new Forecast(new Value(total, this, horizon, totalError, quantile), periods);
    }

    // An interval is centered on the unrounded expectation, even when the point
    // displayed to the caller cannot represent that expectation exactly.
    private sealed class Value(double point, LocalLevelModel model, int periods, double error, StudentTQuantile quantile)
        : ForecastValue(point)
    {
        protected override (double Lower, double Upper) GetIntervalCore(double level)
        {
            var (value, exponent) = quantile.Get(level);
            return (model.End(periods, -value, error, exponent), model.End(periods, value, error, exponent));
        }
    }

    private double End(int periods, double quantile, double error, int exponent) =>
        mean.Evaluate(periods, quantile, error, exponent);
}
