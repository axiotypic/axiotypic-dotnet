// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Forecasting;

public sealed class StructuralPathTests
{
    private const double Normal95 = 1.6448536269514722;

    // The average of this history settles after 1,024 settings, and that of the next one does not settle.
    private static readonly double[] s_quarters = Readings("season_quarters");
    private static readonly double[] s_twoYears = Readings("two_years");
    private static readonly double[] s_fastSlope = Readings("fast_slope");

    private static double[] Readings(string name) =>
    [
        .. ReferenceFile.Find(ReferenceFile.Load("structural_settings.json").GetProperty("cases"), name).GetProperty("history")
            .EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Null ? double.NaN : v.GetDouble()),
    ];

    private static SimulatedForecast Simulate(AveragedStructuralModel model, int horizon, int paths, ulong seed, long run = 0,
        int workers = 1) => model.Forecast(horizon, paths, seed, run, workers, TestContext.Current.CancellationToken);

    /// <summary>Compares the joint future of a setting with the exact filter, for both kinds of contrast.</summary>
    [Theory]
    [InlineData(0, 0, 0, 0.8)]
    [InlineData(0.1, 0.01, 0.5, 0.98)]
    [InlineData(0.3, 0.05, 0.1, 0.9)]
    [InlineData(1, 0.2, 0, 0.8)]
    public void TheFutureOfASettingMatchesTheFilter(double gain, double slope, double season, double damping)
    {
        const double Tolerance = 1e-8;
        var history = Array.ConvertAll(s_twoYears, v => v - 200);
        history[15] = history[^1] = double.NaN;
        var regression = new StructuralRegression(history, hasSlope: true, 12);
        var setting = new StructuralShares(gain, slope, season, damping);
        var evidence = regression.Evaluate(setting);
        var future = regression.GetFuture(setting, 30);
        var forecast = new StructuralForecaster(Trend.Damped, 12, setting.GetVariances(1), damping).Fit(history).Forecast(30);
        for (var month = 0; month < 30; month++)
        {
            var (lower, upper) = forecast.Periods[month].GetInterval(0.9);
            var error = (upper - lower) / (2 * Normal95);
            Assert.Equal(forecast.Periods[month].Point, future.Means[month], Tolerance * error);
            Assert.Equal(error, Math.Sqrt(future.Factor[month].Sum(v => v * v)), Tolerance * error);
        }

        // The total needs the covariances too.
        var (low, high) = forecast.Total.GetInterval(0.9);
        var total = Enumerable.Range(0, 30).Sum(i => Math.Pow(future.Factor.Sum(line => i < line.Length ? line[i] : 0), 2));
        Assert.Equal((high - low) / (2 * Normal95), Math.Sqrt(total), Tolerance * (high - low));
        Assert.Equal(evidence.Year, future.Means.Take(12).Sum(), Tolerance * (high - low));
        Assert.Equal(evidence.Month, future.Means[0], Tolerance * (high - low));

        var shorter = regression.GetFuture(setting, 7);
        Assert.Equal(future.Means[..7], shorter.Means);
        Assert.Equal(future.Factor[..7], shorter.Factor);
    }

    /// <summary>Compares counts of paths with exact binomial limits, at a family error of 1% over the eight quantiles.</summary>
    [Theory]
    [InlineData("season_quarters")]
    [InlineData("trend")]
    public void SimulatedEndpointsMatchTheMixtureAtEightQuantiles(string name)
    {
        const int Paths = 65_536;
        var history = Readings(name);
        history = history[Array.FindIndex(history, double.IsFinite)..];
        var (trend, season) = name == "trend" ? (Trend.Linear, 1) : (Trend.None, 4);
        var mixture = new StructuralEstimation(history, trend, season).Average().Posterior;
        var regression = new StructuralRegression(history, trend != Trend.None, season);
        var evidence = mixture.Settings.ToArray().Select(regression.Evaluate).ToArray();
        var student = new StudentTDistribution(mixture.DegreesOfFreedom);
        var forecast = Simulate(Forecasters.Structural(trend, season).Fit(history), 12, Paths, seed: 235, workers: -1);
        double[] firstMonth = [.. Enumerable.Range(0, Paths).Select(i => forecast.GetPath(i)[0])];

        // Take each month from another path. The months keep their ranges and lose what they share.
        double[] mixedTotals =
        [
            .. Enumerable.Range(0, Paths).Select(i =>
                Enumerable.Range(0, 12).Sum(month => forecast.GetPath((i + month) % Paths)[month])),
        ];

        Assert.Equal(0, CountOutsideLimits(firstMonth, value => Probability(value, e => (e.Month, e.MonthVariance))));
        Assert.Equal(0, CountOutsideLimits(forecast.PathTotals, value => Probability(value, e => (e.Year, e.YearVariance))));
        Assert.InRange(CountOutsideLimits(mixedTotals, value => Probability(value, e => (e.Year, e.YearVariance))), 6, 8);

        double Probability(double value, Func<StructuralEvidence, (double Mean, double Variance)> part)
        {
            var sum = 0.0;
            for (var i = 0; i < evidence.Length; i++)
            {
                var (mean, variance) = part(evidence[i]);
                var scale = Math.Sqrt(evidence[i].Squares / mixture.DegreesOfFreedom * variance);
                sum += mixture.Weights[i] * student.CumulativeProbability((value - mean) / scale);
            }

            return sum;
        }
    }

    private static int CountOutsideLimits(IReadOnlyList<double> sample, Func<double, double> cumulative)
    {
        double[] probabilities = [0.005, 0.025, 0.05, 0.25, 0.75, 0.95, 0.975, 0.995];
        var tail = 0.01 / probabilities.Length / 2;

        return probabilities.Count(probability =>
        {
            var (lower, upper) = (-1e6, 1e6);
            for (var i = 0; i < 60; i++)
            {
                var middle = 0.5 * (lower + upper);
                (lower, upper) = cumulative(middle) < probability ? (middle, upper) : (lower, middle);
            }

            var count = sample.Count(value => value <= upper);
            var binomial = new BinomialDistribution(sample.Count, probability);

            return binomial.CumulativeProbability(count) <= tail || binomial.UpperProbability(count - 1) <= tail;
        });
    }

    [Fact]
    public void ASettingIsChosenAsOftenAsItsWeight()
    {
        var evidence = new StructuralEvidence(0, 1, 0, 1, 0, 1);
        var settings = Enumerable.Range(0, 5).Select(i => new StructuralShares(i / 8.0, 0, 0, 1)).ToArray();
        double[] logWeights = [double.NegativeInfinity, 0, double.NegativeInfinity, Math.Log(3), double.NegativeInfinity];
        var mixture = new StructuralMixture(settings, [.. Enumerable.Repeat(evidence, 5)], logWeights, 5);

        Assert.Equal(1, mixture.Choose(0));
        Assert.Equal(1, mixture.Choose(0.2499));
        Assert.Equal(3, mixture.Choose(0.2501));
        Assert.Equal(3, mixture.Choose(Math.BitDecrement(1)));
    }

    [Fact]
    public void WorkersCannotChangeAReplay()
    {
        var model = Forecasters.Structural(Trend.None, 4).Fit(s_quarters);
        var expected = Simulate(model, 5, 1_000, seed: 42, run: 3);

        foreach (var workers in (int[])[2, 7, -1])
        {
            var actual = Simulate(model, 5, 1_000, seed: 42, run: 3, workers: workers);
            Assert.Equal(expected.PathTotals, actual.PathTotals);
            for (var i = 0; i < 1_000; i++)
            {
                Assert.True(expected.GetPath(i).SequenceEqual(actual.GetPath(i)));
            }
        }

        // A second fit of the same history gives the same paths.
        var again = Forecasters.Structural(Trend.None, 4).Fit(s_quarters);
        Assert.Equal(expected.PathTotals, Simulate(again, 5, 1_000, seed: 42, run: 3).PathTotals);
    }

    [Fact]
    public void ALargerForecastKeepsTheValuesOfASmallerOne()
    {
        var model = Forecasters.Structural(Trend.None, 4).Fit(s_quarters);
        var small = Simulate(model, 3, 20, seed: 1);
        var large = Simulate(model, 40, 70, seed: 1);

        for (var i = 0; i < small.PathCount; i++)
        {
            Assert.True(small.GetPath(i).SequenceEqual(large.GetPath(i)[..3]));
            Assert.Equal(small.GetPath(i).ToArray().Sum(), small.PathTotals[i], 1e-10);
        }

        Assert.DoesNotContain(small.PathTotals[0], Simulate(model, 3, 20, seed: 2).PathTotals);
        Assert.DoesNotContain(small.PathTotals[0], Simulate(model, 3, 20, seed: 1, run: 1).PathTotals);
        Assert.Equal(20, small.PathTotals.Distinct().Count());
    }

    /// <summary>Repeats single paths, the last one first, from the documented layout of a stream.</summary>
    [Fact]
    public void EachPathReplaysAloneFromItsRunAndNumber()
    {
        var mixture = new StructuralEstimation(s_quarters, Trend.None, 4).Average().Posterior;
        double[] history = s_quarters[Array.FindIndex(s_quarters, double.IsFinite)..];
        var regression = new StructuralRegression(history, hasSlope: false, 4);
        var forecast = Simulate(Forecasters.Structural(Trend.None, 4).Fit(s_quarters), 6, 30, seed: 7, run: uint.MaxValue);
        for (var path = 29; path >= 0; path--)
        {
            var random = PhiloxStreams.Create(7, RandomStreamOperation.NumericsForecast, uint.MaxValue, path);
            var setting = mixture.Settings[mixture.Choose(random.NextDouble())];
            var scale = regression.Evaluate(setting).Squares / new ChiSquaredDistribution(mixture.DegreesOfFreedom).Sample(random);
            var future = regression.GetFuture(setting, 6);
            var normals = Enumerable.Range(0, 6).Select(_ => NormalDistribution.Standard.Sample(random)).ToArray();
            for (var month = 0; month < 6; month++)
            {
                var error = future.Factor[month].Select((v, i) => v * normals[i]).Sum();
                Assert.Equal(future.Means[month] + Math.Sqrt(scale) * error, forecast.GetPath(path)[month], 1e-9);
            }
        }
    }

    [Fact]
    public void AnAverageThatDoesNotSettleGivesAForecastThatSaysSo()
    {
        var model = Forecasters.Structural(Trend.Damped, 12).Fit(s_twoYears);
        var forecast = model.Forecast(12);

        Assert.False(model.IsStable);
        Assert.True(model.Warnings.HasFlag(ForecastWarnings.AverageNotSettled));
        Assert.Equal(model.Warnings, forecast.Warnings);
        Assert.StartsWith("Warning: The average over the settings did not settle.", forecast.ToString(), StringComparison.Ordinal);
        Assert.True(double.IsFinite(forecast.Total.GetInterval(0.9).Upper));

        // The separate calculation in structural_settings.json gives these. Allow 1% for 10,000 paths beside the 0.5%.
        var (lower, upper) = forecast.Total.GetInterval(0.9);
        Assert.Equal(2541.2, lower, 0.03 * 120);
        Assert.Equal(2661.6, upper, 0.03 * 120);
    }

    [Fact]
    public void ASlopeBeyondTheRangeIsReported()
    {
        var model = Forecasters.Structural(Trend.Linear, 12).Fit(s_fastSlope);
        var forecast = Simulate(model, 3, 100, seed: 1);
        var best = model.GetBestSetting().Model.Forecast(3);

        Assert.True(model.IsStable);
        Assert.Equal(ForecastWarnings.SlopeNearLimit, forecast.Warnings);
        Assert.Equal(ForecastWarnings.SlopeNearLimit, best.Warnings);
        Assert.StartsWith("Warning: The slope may change faster", forecast.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ABacktestCarriesOnAndCountsTheAveragesThatDidNotSettle()
    {
        var method = new AveragedStructuralForecaster(Trend.None, 4, maxSettings: 256);
        var report = Backtest.Run(method, Series.Create(s_quarters), horizon: 2, origins: 3, season: 4);

        Assert.Equal(3, report.Method.UnsettledCount);
        Assert.Equal(0, report.LastValue.UnsettledCount);
        Assert.StartsWith(
            "Test on past data: 3 starting points, 2 periods ahead, season of 4.\n\nWarning: The average over the settings did "
                + "not settle for 3 of the 3 forecasts of Level and season (4), averaged.",
            report.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

        var settled = Backtest.Run(Forecasters.LastValue(), Series.Create(s_quarters), horizon: 2, origins: 3, season: 4);
        Assert.DoesNotContain("did not settle", settled.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void ABacktestCannotSeeTheMonthsItHoldsOut()
    {
        var values = (double[])s_quarters.Clone();
        var method = Forecasters.Structural(Trend.None, 4);
        var before = Backtest.Run(method, Series.Create(values), horizon: 2, origins: 1, season: 4).Method.Total.Predictions[0];
        values[^1] += 1000;
        values[^2] -= 500;
        var after = Backtest.Run(method, Series.Create(values), horizon: 2, origins: 1, season: 4).Method.Total.Predictions[0];

        Assert.Equal((before.Point, before.Lower, before.Upper), (after.Point, after.Lower, after.Upper));
        Assert.NotEqual(before.Outcome, after.Outcome);
        var direct = method.Fit(values.AsSpan(0, before.HistoryLength)).Forecast(2);
        Assert.Equal(direct.Total.Point, before.Point);
    }

    [Fact]
    public void TheModelReportsTheAverageAndTheBestSetting()
    {
        var model = Forecasters.Structural(Trend.None, 4).Fit(s_quarters);
        var best = model.GetBestSetting();
        var direct = Forecasters.Structural(Trend.None, 4, best.LevelVariance, best.MeasurementVariance,
            seasonVariance: best.SeasonVariance).Fit(s_quarters).Forecast(8);

        Assert.True(model.IsStable);
        Assert.Equal(model.Rounds.Sum(r => r.SettingCount), model.Average.SettingCount);
        Assert.InRange(model.Average.EffectiveCount, 0.1 * model.Average.SettingCount, model.Average.SettingCount);
        Assert.Equal((0.0, 1.0), (model.Average.TrendVariance, model.Average.Damping));
        Assert.True(model.Average.SeasonVariance > 0 && model.Average.LevelVariance > 0 && model.Average.MeasurementVariance > 0);
        Assert.Same(best, model.GetBestSetting());
        Assert.Equal((0.0, 1.0), (best.TrendVariance, best.Damping));
        Assert.Equal(direct.Total.GetInterval(0.9), best.Model.Forecast(8).Total.GetInterval(0.9));

        // The best setting treats the variances as known, so its range is narrower.
        var (lower, upper) = Simulate(model, 8, 4_000, seed: 1).Total.GetInterval(0.9);
        var (least, most) = direct.Total.GetInterval(0.9);
        Assert.True(most - least < upper - lower);
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        Assert.Throws<ArgumentOutOfRangeException>("trend", () => Forecasters.Structural((Trend)3, 12));
        Assert.Throws<ArgumentOutOfRangeException>("season", () => Forecasters.Structural(Trend.None, 0));
        var level = Assert.Throws<ArgumentException>("trend", () => Forecasters.Structural(Trend.None, 1));
        Assert.Contains("Forecasters.LocalLevel()", level.Message, StringComparison.Ordinal);

        var method = Forecasters.Structural(Trend.None, 4);
        Assert.Throws<ArgumentException>("history", () => method.Fit([1, 2, 3, 4, 6, 5]));
        Assert.Throws<ArgumentException>("history", () => method.Fit([1, 2, 3, 4, 5, 6, 7, double.PositiveInfinity]));
        Assert.Throws<InvalidOperationException>(() => method.Fit([1, 2, 3, 4, 1, 2, 3, 4]));

        var model = method.Fit(s_quarters);
        Assert.Throws<ArgumentOutOfRangeException>("horizon", () => model.Forecast(0));
        Assert.Throws<ArgumentOutOfRangeException>("paths", () => Simulate(model, 1, 0, seed: 1));
        Assert.Throws<ArgumentOutOfRangeException>("run", () => Simulate(model, 1, 1, seed: 1, run: -1));
        Assert.Throws<ArgumentOutOfRangeException>("run", () => Simulate(model, 1, 1, seed: 1, run: 1L + uint.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () => Simulate(model, 1, 1, seed: 1, workers: 0));
        Assert.Throws<OverflowException>(() => Simulate(model, int.MaxValue, int.MaxValue, seed: 1));
        Assert.Throws<OperationCanceledException>(
            () => model.Forecast(1, 1, seed: 1, cancellationToken: new CancellationToken(canceled: true)));
    }
}
