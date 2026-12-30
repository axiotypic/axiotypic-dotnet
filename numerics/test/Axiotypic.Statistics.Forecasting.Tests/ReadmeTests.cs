// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Forecasting.StateSpace;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Runs the C# examples of the library's README. If a result here changes, change it there too.</summary>
public sealed class ReadmeTests
{
    private static readonly Series<double> s_income = Series.Create(
    [
        344.0, 351, 403, 401, 425, 392, 341, 336, 403, 426, 452, 535,
        347, 371, 425, 390, 415, 387, 325, 338, 421, 423, 469, 530,
        326, 351, 408, 398, 421, 372, 332, 320, 417, 426, 460, 556,
        319, 353, 419, 403, 427, 403, 355, 350, 444, 439, 454, 564,
        363, 366, 431, 422, 425, 400, 355, 345, 437, 451, 472, 562,
    ]);

    [Fact]
    public void TheForecastOfNextYearMatches()
    {
        var method = Forecasters.LastSeason(season: 12);
        var forecast = method.Fit(s_income).Forecast(horizon: 12);
        var january = forecast.Periods[0].Point;
        var total = forecast.Total;
        var hasRange = total.TryGetInterval(0.90, out var interval);

        Assert.Equal(363.0, january);
        Assert.Equal(5029.0, total.Point);
        Assert.True(hasRange);
        Assert.Equal(total.GetInterval(0.90), interval);
        Assert.Equal((4939.0, 5119.0), (Math.Round(interval.Lower), Math.Round(interval.Upper)));
    }

    [Fact]
    public void TheSimulatedYearMatches()
    {
        var visits = Series.Create([52.0, 48, 55, 61, 57, double.NaN, 63, 60, 66, 58, 64, 69]);
        var model = Forecasters.LocalLevel().Fit(visits);
        var year = model.Forecast(
            horizon: 12, paths: 10_000, seed: 42, cancellationToken: TestContext.Current.CancellationToken);
        var (low, high) = year.Total.GetInterval(level: 0.90);
        var fewer = year.PathTotals.Count(total => total < 700);
        var chance = (double)fewer / year.PathCount;

        Assert.Equal((636.0, 960.0), (Math.Round(low), Math.Round(high)));
        Assert.Equal(0.15, Math.Round(chance, 2));
        Assert.Equal(0.60, Math.Round(model.Average.Gain, 2));
        Assert.Equal(0.59, Math.Round(model.GetBestSetting().Gain, 2));
    }

    [Fact]
    public void ThePositionAndSpeedMatch()
    {
        var start = FilterState.Create([0, 1], new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]));
        var move = new StateTransition(new([1, 1, 0, 1], [2, 2]), offset: [0, 0], new([0, 0, 0, 0.5], [2, 2]));
        var sensor = new StateMeasurement(new([1, 0], [1, 2]), offset: [0], new([1], [1, 1]));
        double[] positions = [0.5, 1, double.NaN, 4];
        FilterPeriod[] periods = [.. positions.Select(x => new FilterPeriod(move, sensor, [x]))];
        var last = KalmanFilter.Run(start, StartingTime.FirstPeriod, periods);

        Assert.True(last.Succeeded);
        Assert.Equal((3.86, 1.32), (Math.Round(last.Mean[0], 2), Math.Round(last.Mean[1], 2)));
        Assert.Equal(0.91, Math.Round(last.Covariance[1, 1], 2));

        // statsmodels 0.15.0 gives the same results.
        Assert.Equal(313.0 / 81, last.Mean[0], 1e-12);
        Assert.Equal(107.0 / 81, last.Mean[1], 1e-12);
        Assert.Equal(74.0 / 81, last.Covariance[1, 1], 1e-12);
        Assert.Equal(-4.757157944694956, last.LogLikelihood, 1e-12);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheAveragedTrendAndSeasonMatch()
    {
        var seasonal = Forecasters.Structural(Trend.Damped, season: 12).Fit(s_income);
        var next = seasonal.Forecast(horizon: 12, paths: 10_000, seed: 42,
            cancellationToken: TestContext.Current.CancellationToken);
        var (lowest, highest) = next.Total.GetInterval(level: 0.90);
        var (least, most) = seasonal.GetBestSetting().Model.Forecast(12).Total.GetInterval(level: 0.90);

        Assert.Equal((4844.0, 5256.0), (Math.Round(lowest), Math.Round(highest)));
        Assert.Equal(ForecastWarnings.None, next.Warnings);
        Assert.Equal((4894.0, 5187.0), (Math.Round(least), Math.Round(most)));
    }

    [Fact]
    public void TheTrendAndSeasonMatch()
    {
        var structural = Forecasters.Structural(Trend.Damped, season: 12, levelVariance: 20, measurementVariance: 80,
            trendVariance: 0.1, seasonVariance: 5, damping: 0.9);
        var nextYear = structural.Fit(s_income).Forecast(horizon: 12);
        var nextJanuary = nextYear.Periods[0].Point;
        var (least, most) = nextYear.Total.GetInterval(level: 0.90);

        Assert.Equal((355.0, 4798.0, 5293.0), (Math.Round(nextJanuary), Math.Round(least), Math.Round(most)));
    }

    [Fact]
    public void TheReportMatches()
    {
        var report = Backtest.Run(new StraightLine(), s_income, horizon: 12, origins: 24, season: 12);
        var totalError = report.LastSeason.Total.MeanAbsoluteError;

        Assert.Equal(116.7, Math.Round(totalError, 1));
        const string start = """
            Test on past data: 24 starting points, 12 periods ahead, season of 12.

            Single periods    Error  Scaled error  Held by 90% range
            ----------------  -----  ------------  -----------------
            Straight line     46.34        0.9517                  -
            Last value        65.79         1.352                98%
            Last season (12)  13.66        0.2789                77%

            Total of 12       Error  Scaled error  Held by 90% range
            ----------------  -----  ------------  -----------------
            Straight line     138.4         2.857                  -
            Last value        558.7         11.48               100%
            Last season (12)  116.7         2.369                38%

            """;
        var text = report.ToString(CultureInfo.InvariantCulture);
        Assert.StartsWith(start.ReplaceLineEndings("\n"), text, StringComparison.Ordinal);
        Assert.Contains("For the total, Straight line did not beat Last season (12).", text, StringComparison.Ordinal);
    }

    private sealed class StraightLine() : Forecaster("Straight line")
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
}
