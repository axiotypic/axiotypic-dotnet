// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

/// <summary>The filtered state at the last calendar row, with fixed process and measurement variances.</summary>
internal sealed class LocalLevelModel(double level, double variance, double logLikelihood,
    double levelVariance, double measurementVariance, int shift) : ForecastModel
{
    internal double Level { get; } = level;
    internal double Variance => Math.ScaleB(variance, -2 * shift);
    internal double LogLikelihood { get; } = logLikelihood;

    internal double PeriodVariance(int ahead) => Math.ScaleB(ScaledPeriodVariance(ahead), -2 * shift);

    internal double TotalVariance(int horizon) => Math.ScaleB(ScaledTotalVariance(horizon), -2 * shift);

    private double ScaledPeriodVariance(int ahead) => variance + ahead * levelVariance + measurementVariance;

    // The terminal level affects every period. Each future change affects one fewer period than the last.
    private double ScaledTotalVariance(int horizon) => (double)horizon * horizon * variance
        + SumOfSquares(horizon) * levelVariance + horizon * measurementVariance;

    private static double SumOfSquares(double h) => h * (h + 1) * (2 * h + 1) / 6;

    protected override Forecast ForecastCore(int horizon)
    {
        var total = horizon * Level;
        if (!double.IsFinite(total))
        {
            throw new OverflowException("The forecast total is too large for a double.");
        }

        var quantile = new StudentTQuantile(double.PositiveInfinity);
        var periods = new ForecastValue[horizon];
        for (var i = 0; i < horizon; i++)
        {
            periods[i] = Create(Level, ScaledPeriodVariance(i + 1), i + 1, false, quantile);
        }

        return new Forecast(periods, Create(total, ScaledTotalVariance(horizon), horizon, true, quantile));
    }

    private ForecastValue Create(double point, double errorVariance, int count, bool total, StudentTQuantile quantile)
    {
        // A standard error can be representable even when its square overflows.
        var error = double.IsFinite(errorVariance) ? Math.Sqrt(errorVariance)
            : double.Hypot(double.Hypot((total ? count : 1) * Math.Sqrt(variance),
                Math.Sqrt(total ? SumOfSquares(count) : count) * Math.Sqrt(levelVariance)),
                Math.Sqrt(total ? count : 1) * Math.Sqrt(measurementVariance));
        return ForecastValue.FromStudentT(point, new Scaled(error, -shift).Normalize(), quantile);
    }
}
