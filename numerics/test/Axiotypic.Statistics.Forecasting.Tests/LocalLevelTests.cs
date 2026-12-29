// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Forecasting;

public sealed class LocalLevelTests
{
    private const double Tolerance = 1e-12;
    private const double Normal95 = 1.6448536269514722;

    [Theory]
    [InlineData(1)]
    [InlineData(1e32)]
    public void AConstantLevelPreservesTheMeanInEveryOrder(double noise)
    {
        // The sum is exactly 2. A rounded intermediate mean can erase it.
        const double C = 1e16;
        double[] values = [C, C + 2, -2 * C];
        var method = Forecasters.LocalLevel(0, noise);
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                if (i == j)
                {
                    continue;
                }

                var a = values[i];
                var b = values[j];
                var c = values[3 - i - j];
                var diffuse = method.Fit([a, b, double.NaN, c]);
                var finite = Forecasters.LocalLevel(0, noise, a, noise).Fit([b, c]);
                foreach (var fit in new[] { diffuse, finite })
                {
                    var forecast = fit.Forecast(3);
                    Assert.Equal(2.0 / 3, forecast.Periods[0].Point, Tolerance);
                    Assert.Equal(2, forecast.Total.Point, Tolerance);
                }
            }
        }
    }

    [Fact]
    public void AFinitePriorKeepsItsOwnWeightAcrossCancellation()
    {
        // In units of prior precision each reading has weight two.
        var method = Forecasters.LocalLevel(0, 1, initialLevel: 1e16, initialVariance: 2);
        var fit = Assert.IsType<LocalLevelModel>(method.Fit([1, double.NaN, -5e15]));
        Assert.Equal(0.4, fit.Level, Tolerance);
        Assert.Equal(0.4, fit.Variance, Tolerance);
        Assert.Equal(2, fit.Forecast(5).Total.Point);
    }

    [Theory]
    [InlineData(-1e16, 0.5)]
    [InlineData(-9999999999999998d, 1.5)]
    public void AChangingLevelRetainsTheCorrectionAcrossASignChange(double last, double expected)
    {
        // Each gain is one half. The first level is exactly 10^16 + 1.
        var method = Forecasters.LocalLevel(0.5, 1, 1e16, 1);
        var forecast = method.Fit([1e16 + 2, last]).Forecast(2);
        Assert.Equal(expected, forecast.Periods[0].Point);
        Assert.Equal(2 * expected, forecast.Total.Point);
    }

    [Theory]
    [InlineData(1e16)]
    [InlineData(-1e16)]
    public void TotalsAndBothIntervalEndsRoundOnlyAfterTranslation(double origin)
    {
        // The exact level is origin + 1. All expected ends are rounded once after translation.
        var method = Forecasters.LocalLevel(0.5, 1, origin, 1);
        var forecast = method.Fit([origin + 2]).Forecast(3);
        for (var i = 0; i < 3; i++)
        {
            var width = Normal95 * Math.Sqrt(2 + 0.5 * i);
            var period = forecast.Periods[i];
            Assert.Equal(origin + 1, period.Point);
            Assert.Equal((origin + (1 - width), origin + (1 + width)), period.GetInterval(0.9));
        }

        var totalWidth = Normal95 * Math.Sqrt(14.5);
        Assert.Equal(3 * origin + 3, forecast.Total.Point);
        Assert.Equal((3 * origin + (3 - totalWidth), 3 * origin + (3 + totalWidth)), forecast.Total.GetInterval(0.9));
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(double.Epsilon)]
    public void AGapCanHaveAnUnrepresentablePredictionAndTinyNoise(double noise)
    {
        // S = 2e308 + 2R, gain rounds to one, posterior variance rounds to R.
        var method = Forecasters.LocalLevel(1e308, noise);
        var fit = Assert.IsType<LocalLevelModel>(method.Fit([0, double.NaN, 1]));
        Assert.Equal(1, fit.Level);
        Assert.Equal(noise, fit.Variance);
        Assert.Equal(-Math.Log(2 * Math.PI) - 0.5 * (Math.Log(2) + Math.Log(1e308)), fit.LogLikelihood, Tolerance);
        var forecast = fit.Forecast(1).Total;
        Assert.Equal(1, forecast.Point);
        Assert.Equal(Normal95, forecast.GetInterval(0.9).Upper / 1e154, Tolerance);
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(-4, 0)]
    [InlineData(1, 0)]
    [InlineData(4, 1)]
    [InlineData(1, 1)]
    public void LargeCovariancesPreserveSubnormalObservations(int units, double change)
    {
        // The gain is one half. Even a correction below the representable range
        // can contribute to the two-period total.
        var y = units * double.Epsilon;
        var fit = Forecasters.LocalLevel(change, 1e308, 0, 1e308).Fit([y]);
        var forecast = fit.Forecast(2);
        Assert.Equal(y / 2, forecast.Periods[0].Point);
        Assert.Equal(y, forecast.Total.Point);
    }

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
        Assert.Equal(36 - Normal95 * Math.Sqrt(14.5), interval.Lower, Tolerance);
        Assert.Equal(36 + Normal95 * Math.Sqrt(14.5), interval.Upper, Tolerance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ThePublicMonthlyRangesIncludeEveryTransition(int trailingGaps)
    {
        var method = Forecasters.LocalLevel(0.5, 1, initialLevel: 10, initialVariance: 1);
        double[] history = [10, 12, 11, 13, double.NaN, double.NaN];
        var forecast = method.Fit(history.AsSpan(0, 4 + trailingGaps)).Forecast(3);
        double[] variances = trailingGaps == 0 ? [2, 2.5, 3] : [3, 3.5, 4];
        for (var i = 0; i < variances.Length; i++)
        {
            var period = forecast.Periods[i];
            Assert.Equal(12, period.Point);
            Assert.True(period.TryGetInterval(0.9, out var range));
            var width = Normal95 * Math.Sqrt(variances[i]);
            Assert.Equal(12 - width, range.Lower, Tolerance);
            Assert.Equal(12 + width, range.Upper, Tolerance);
        }
    }

    [Fact]
    public void SmallCorrectionsSurviveUntilTheFinalLevelIsRounded()
    {
        const double Origin = 1e16;
        var method = Forecasters.LocalLevel(0.5, 1, initialLevel: Origin, initialVariance: 1);
        var fit = Assert.IsType<LocalLevelModel>(method.Fit([Origin + 2, Origin + 2, Origin + 2]));
        // Gains of one half give displacements 1, 1.5 and 1.75, with residuals 2, 1 and 0.5.
        Assert.Equal(Origin + 2, fit.Forecast(1).Total.Point);
        Assert.Equal(-1.5 * Math.Log(4 * Math.PI) - 5.25 / 4, fit.LogLikelihood, Tolerance);
    }

    [Theory]
    [InlineData(false, 1e6)]
    [InlineData(true, 1e6)]
    [InlineData(false, 1e16)]
    [InlineData(true, 1e16)]
    public void ACommonOffsetPreservesTheLikelihood(bool diffuse, double origin)
    {
        LocalLevelModel Fit(double start)
        {
            var method = diffuse ? Forecasters.LocalLevel(0.3, 1) : Forecasters.LocalLevel(0.3, 1, start, 1);
            return Assert.IsType<LocalLevelModel>(method.Fit(
                [double.NaN, start, start + 2, double.NaN, start + 2, start + 4]));
        }

        var centered = Fit(0);
        var shifted = Fit(origin);
        Assert.Equal(centered.LogLikelihood, shifted.LogLikelihood, Tolerance);
        Assert.Equal(centered.Variance, shifted.Variance);
        Assert.Equal(origin + centered.Level, shifted.Level);
    }

    [Fact]
    public void APreciseReadingFarFromTheStartingLevelKeepsItsDigits()
    {
        var method = Forecasters.LocalLevel(1, 0, initialLevel: 1e16, initialVariance: 1);
        var fit = method.Fit([1, 2, 3]);
        Assert.Equal(3, fit.Forecast(1).Total.Point);
    }

    [Fact]
    public void ExactReadingsKeepTheirUnitsEvenWithALargeProcessVariance()
    {
        var method = Forecasters.LocalLevel(1e308, 0, initialLevel: 0, initialVariance: 1e308);
        Assert.Equal(double.Epsilon, method.Fit([double.Epsilon]).Forecast(1).Total.Point);
    }

    [Fact]
    public void AHugePriorDoesNotSetTheUnitsOfEveryLaterObservation()
    {
        var u = Math.ScaleB(1, -537);
        var method = Forecasters.LocalLevel(0, double.Epsilon, initialLevel: 0, initialVariance: 1e308);
        var fit = method.Fit([0, u, 2 * u]);
        Assert.Equal(1, fit.Forecast(1).Total.Point / u, Tolerance);
    }

    [Theory]
    [InlineData(-537)]
    [InlineData(511)]
    public void ChangesOfUnitsPreserveGapsAndTheTotal(int exponent)
    {
        var u = Math.ScaleB(1, exponent);
        var method = Forecasters.LocalLevel(u * u, 2 * u * u);
        var fit = Assert.IsType<LocalLevelModel>(method.Fit([double.NaN, u, double.NaN, 3 * u, double.NaN]));
        // After a two-step gap, prediction variance is 4 and innovation variance is 6.
        var expected = -Math.Log(2 * Math.PI) - 0.5 * (Math.Log(6) + 4.0 / 6);
        Assert.Equal(expected, fit.LogLikelihood + Math.Log(u), Tolerance);
        var forecast = fit.Forecast(3);
        Assert.Equal(7.0 / 3, forecast.Periods[0].Point / u, Tolerance);
        Assert.Equal(7 + Normal95 * Math.Sqrt(41), forecast.Total.GetInterval(0.9).Upper / u, Tolerance);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASubnormalVarianceStillGivesWeightToTheLastReading(bool diffuse)
    {
        // In units of u, use three measurements with unit variance and a constant level.
        // A proper N(0,1) prior takes the place of the first observation in the finite case.
        var u = Math.ScaleB(1, -537);
        var method = diffuse ? Forecasters.LocalLevel(0, double.Epsilon)
            : Forecasters.LocalLevel(0, double.Epsilon, 0, double.Epsilon);
        double[] history = diffuse ? [0, u, double.NaN, 2 * u] : [u, double.NaN, 2 * u];
        var fit = Assert.IsType<LocalLevelModel>(method.Fit(history));
        var forecast = fit.Forecast(3);
        Assert.Equal(1, forecast.Periods[0].Point / u, Tolerance);
        var expected = -0.5 * ((diffuse ? 3 : 2) * Math.Log(2 * Math.PI) + Math.Log(3) + 2);
        Assert.Equal(expected, fit.LogLikelihood + 2 * Math.Log(u), Tolerance);
        var range = forecast.Periods[0].GetInterval(0.9);
        Assert.Equal(1 + Normal95 * Math.Sqrt(4.0 / 3), range.Upper / u, Tolerance);
        Assert.Equal(3 - Normal95 * Math.Sqrt(6), forecast.Total.GetInterval(0.9).Lower / u, Tolerance);
    }

    [Fact]
    public void AnInnovationCanExceedTheLargestDouble()
    {
        var fit = Assert.IsType<LocalLevelModel>(Forecasters.LocalLevel(0, 1e308).Fit([0, 0]));
        Assert.Equal(0.5, fit.Variance / 1e308, Tolerance);
        Assert.Equal(-Math.Log(2 * Math.PI) - 0.5 * (Math.Log(2) + Math.Log(1e308)), fit.LogLikelihood, Tolerance);
        var range = fit.Forecast(1).Total.GetInterval(0.9);
        Assert.Equal(Normal95 * Math.Sqrt(1.5), range.Upper / 1e154, Tolerance);
    }

    [Fact]
    public void DiffuseInitializationWaitsForTheFirstReadingAndCountsEveryLaterGap()
    {
        // statsmodels 0.15.0, exact diffuse local level, no burn-in, measurement and level variances 1 and 0.5.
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
    public void ALogLikelihoodTooLargeForADoubleIsRefused()
    {
        // The log density of this reading is about -(1e100)² / (2 × 1e-200) = -5e399.
        Assert.ThrowsAny<ArithmeticException>(() => Forecasters.LocalLevel(0, 1e-200, 0, 0).Fit([1e100]));

        // Each reading has a log density of about -1.4e308. Only their sum is too large.
        var method = Forecasters.LocalLevel(0, 1, 0, 0);
        Assert.Equal(0, method.Fit([1.7e154]).Forecast(1).Total.Point);
        Assert.ThrowsAny<ArithmeticException>(() => method.Fit([1.7e154, 1.7e154]));
    }

    [Fact]
    public void AReadingTooFarFromTheLevelIsRefused()
    {
        // The difference, 3.4e308, is above the largest double.
        Assert.ThrowsAny<ArithmeticException>(() => Forecasters.LocalLevel(0, 1, -1.7e308, 1).Fit([1.7e308]));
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
