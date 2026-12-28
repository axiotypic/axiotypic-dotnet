// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Forecasting;

public sealed class LocalLevelTests
{
    private const double Tolerance = 1e-12;

    [Fact]
    public void TheFirstRowIsAlreadyPredictedAndTheTotalIncludesCovariance()
    {
        var method = Forecasters.LocalLevel(0.5, 1, initialLevel: 10, initialVariance: 1);
        double[] history = [10, 12, 11, 13];
        double[] levels = [10, 11, 11, 12];
        var squaredErrors = 0.0;
        var prediction = 10.0;
        for (var i = 0; i < history.Length; i++)
        {
            var fit = Assert.IsType<LocalLevelModel>(method.Fit(history.AsSpan(0, i + 1)));
            Assert.Equal(levels[i], fit.Level);
            Assert.Equal(0.5, fit.Variance);
            var residual = history[i] - prediction;
            prediction = fit.Level;
            squaredErrors += residual * residual;
            Assert.Equal(-0.5 * ((i + 1) * Math.Log(4 * Math.PI) + squaredErrors / 2), fit.LogLikelihood, Tolerance);
        }

        Assert.Equal(8, squaredErrors);
        var model = Assert.IsType<LocalLevelModel>(method.Fit(history));
        var forecast = model.Forecast(3);
        Assert.Equal(36, forecast.Total.Point);
        Assert.Equal(1, model.PeriodVariance(1) / 2);
        Assert.Equal(1.25, model.PeriodVariance(2) / 2);
        Assert.Equal(1.5, model.PeriodVariance(3) / 2);
        Assert.Equal(7.25, model.TotalVariance(3) / 2);
        Assert.Equal(3.75, Enumerable.Range(1, 3).Sum(model.PeriodVariance) / 2);
        Assert.True(forecast.Total.TryGetInterval(0.9, out var interval));
        const double Normal95 = 1.6448536269514722;
        Assert.Equal(36 - Normal95 * Math.Sqrt(14.5), interval.Lower, Tolerance);
        Assert.Equal(36 + Normal95 * Math.Sqrt(14.5), interval.Upper, Tolerance);
    }

    [Fact]
    public void DiffuseInitializationWaitsForTheFirstReadingAndCountsEveryLaterGap()
    {
        // statsmodels 0.14.6, exact diffuse local level, no burn-in, measurement and level variances 1 and 0.5.
        double[] history = [double.NaN, 10, double.NaN, double.NaN, 14, 9, double.NaN];
        double[] levels = [10, 10, 10, 90.0 / 7, 333.0 / 31, 333.0 / 31];
        double[] variances = [1, 1.5, 2, 5.0 / 7, 17.0 / 31, 65.0 / 62];
        double[] contributions = [-0.9189385332046727, 0, 0, -3.8310343031666423, -4.675850475247913, 0];
        var method = Forecasters.LocalLevel(0.5, 1);
        var logLikelihood = 0.0;
        for (var i = 0; i < levels.Length; i++)
        {
            var fit = Assert.IsType<LocalLevelModel>(method.Fit(history.AsSpan(0, i + 2)));
            logLikelihood += contributions[i];
            Assert.Equal(levels[i], fit.Level, Tolerance);
            Assert.Equal(variances[i], fit.Variance, Tolerance);
            Assert.Equal(logLikelihood, fit.LogLikelihood, Tolerance);
        }

        Assert.Equal(-9.425823311619228, logLikelihood, Tolerance);
        var forecast = method.Fit(history).Forecast(1);
        Assert.Equal(forecast.Periods[0].GetInterval(0.9), forecast.Total.GetInterval(0.9));
    }

    [Fact]
    public void AHistoryOnlyFitCannotSeeTheHeldOutOutcome()
    {
        var method = Forecasters.LocalLevel(0.5, 1);
        double[] values = [10, 12, 11, 13, 14, 15, 18, 20];
        var fitted = method.Fit(values);
        var before = Backtest.Run(method, Series.Create(values), horizon: 2, origins: 2, season: 2);
        var saved = fitted.Forecast(2).Total.GetInterval(0.9);
        values[^1] = 1000;
        var after = Backtest.Run(method, Series.Create(values), horizon: 2, origins: 2, season: 2);
        Assert.Equal(saved, fitted.Forecast(2).Total.GetInterval(0.9));
        Assert.Equal("Local level", before.Method.Name);
        foreach (var (a, b) in new[] { (before.Method, after.Method), (before.LastValue, after.LastValue),
            (before.LastSeason, after.LastSeason) })
        {
            var first = a.Total.Predictions[^1];
            var changed = b.Total.Predictions[^1];
            Assert.NotEqual(first.Outcome, changed.Outcome);
            Assert.Equal(first.Point, changed.Point);
            Assert.Equal(first.Lower, changed.Lower);
            Assert.Equal(first.Upper, changed.Upper);
        }

        values[^1] = double.NaN;
        var missing = Backtest.Run(method, Series.Create(values), horizon: 2, origins: 2, season: 2);
        Assert.Null(missing.Method.Total.Predictions[^1].IsHeld);
    }

    [Fact]
    public void EachFinitePrefixMatchesConditioningOnAllItsObservationsAtOnce()
    {
        // x_t = x_0 + w_1 + ... + w_t. The covariance of two readings counts their shared steps.
        // This dense batch solve uses Cholesky independently of the sequential conditioning code.
        const double Start = 2.5, Prior = 3, Q = 0.25, R = 1.5;
        double[] history = [double.NaN, 1, 4, double.NaN, double.NaN, -2, 3, 6, double.NaN];
        var method = Forecasters.LocalLevel(Q, R, Start, Prior);
        for (var end = 0; end < history.Length; end++)
        {
            var fit = Assert.IsType<LocalLevelModel>(method.Fit(history.AsSpan(0, end + 1)));
            var rows = Enumerable.Range(0, end + 1).Where(i => !double.IsNaN(history[i])).ToArray();
            var n = rows.Length;
            var mean = Start;
            var variance = Prior + end * Q;
            var density = 0.0;
            if (n > 0)
            {
                var covariance = new NumericMatrix<double>(n, n);
                var residual = new double[n];
                var cross = new double[n];
                for (var i = 0; i < n; i++)
                {
                    residual[i] = history[rows[i]] - Start;
                    cross[i] = Prior + rows[i] * Q;
                    for (var j = 0; j < n; j++)
                    {
                        covariance[i, j] = Prior + Math.Min(rows[i], rows[j]) * Q + (i == j ? R : 0);
                    }
                }

                var factor = CholeskyFactorization.Create<double>(covariance.AsTensorSpan());
                var solved = factor.Solve(residual);
                var gain = factor.Solve(cross);
                density = -0.5 * (n * Math.Log(2 * Math.PI) + factor.LogDeterminant());
                for (var i = 0; i < n; i++)
                {
                    mean += cross[i] * solved[i];
                    variance -= cross[i] * gain[i];
                    density -= 0.5 * residual[i] * solved[i];
                }
            }

            Assert.Equal(mean, fit.Level, Tolerance);
            Assert.Equal(variance, fit.Variance, Tolerance);
            Assert.Equal(density, fit.LogLikelihood, Tolerance);
            Assert.Equal(mean, fit.Forecast(1).Periods[0].Point, Tolerance);
            Assert.Equal(variance + Q + R, fit.PeriodVariance(1), Tolerance);
        }
    }

    [Fact]
    public void ANoiselessReadingFixesTheStateUntilTheNextTransition()
    {
        var method = Forecasters.LocalLevel(2, 0);
        var fit = Assert.IsType<LocalLevelModel>(method.Fit([3, 7, double.NaN]));
        Assert.Equal(7, fit.Level);
        Assert.Equal(2, fit.Variance);
        Assert.Equal(4, fit.PeriodVariance(1));
        var exact = Forecasters.LocalLevel(0, 0);
        Assert.Equal((3d, 3d), exact.Fit([3]).Forecast(1).Total.GetInterval(0.95));
        Assert.Throws<InvalidOperationException>(() => exact.Fit([3, 3]));
    }

    [Fact]
    public void AnUnknownStartingLevelRequiresAtLeastOneReading()
    {
        var method = Forecasters.LocalLevel(0.5, 1);
        Assert.Throws<ArgumentException>(() => method.Fit(Array.Empty<double>()));
        Assert.Throws<ArgumentException>(() => method.Fit([double.NaN, double.NaN]));
        Assert.Throws<ArgumentException>(() => method.Fit([double.PositiveInfinity]));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void VariancesMustBeNonnegativeAndFinite(double bad)
    {
        Assert.Throws<ArgumentOutOfRangeException>("levelVariance", () => Forecasters.LocalLevel(bad, 1));
        Assert.Throws<ArgumentOutOfRangeException>("measurementVariance", () => Forecasters.LocalLevel(0, bad));
        Assert.Throws<ArgumentOutOfRangeException>("initialVariance", () => Forecasters.LocalLevel(0, 1, 3, bad));
        if (!double.IsFinite(bad))
        {
            Assert.Throws<ArgumentOutOfRangeException>("initialLevel", () => Forecasters.LocalLevel(0, 1, bad, 1));
        }
    }

    [Fact]
    public void SmallChangesAcrossAGapAccumulateBeforeRounding()
    {
        var method = Forecasters.LocalLevel(1, 1, initialLevel: 3, initialVariance: 1e16);
        double[] missing = [double.NaN, double.NaN, double.NaN, double.NaN, double.NaN];
        var model = Assert.IsType<LocalLevelModel>(method.Fit(missing));
        Assert.Equal(1e16 + 4, model.Variance);
        Assert.Equal(0, model.LogLikelihood);
        Assert.Equal(3, model.Level);
    }

    [Fact]
    public void ARangeCanBeFiniteEvenWhenItsVarianceOverflows()
    {
        var method = Forecasters.LocalLevel(double.MaxValue, 0);
        var forecast = method.Fit([0]).Forecast(3);
        Assert.True(forecast.Total.TryGetInterval(0.9, out var interval));
        Assert.True(double.IsFinite(interval.Upper));
        Assert.Equal(1.6448536269514722 * Math.Sqrt(14), interval.Upper / Math.Sqrt(double.MaxValue), Tolerance);
        Assert.Throws<OverflowException>(() => method.Fit([0, double.NaN, double.NaN]));
        Assert.Throws<OverflowException>(() => method.Fit([double.MaxValue]).Forecast(2));
    }
}
