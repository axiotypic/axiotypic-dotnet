// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.Forecasting;

public sealed class LocalLevelPathTests
{
    private const double Missing = double.NaN;

    private static readonly double[] s_gaps = [Missing, 1, 3, Missing, 2, 5, 4, Missing, Missing, 7, 6, Missing];

    // Two separate groups of settings explain this history. The second group holds 78% of the weight.
    private static readonly double[] s_twoModes = [-3, -2, 7, 4, 6, 7, 1, 5, -6];

    public static TheoryData<string> Histories => ["gaps", "two modes"];

    /// <summary>Compares counts of paths with exact binomial limits, at a family error of 1% over the eight quantiles.</summary>
    [Theory]
    [MemberData(nameof(Histories))]
    public void SimulatedEndpointsMatchTheMixtureAtEightQuantiles(string name)
    {
        const int Paths = 65_536;
        var history = name == "gaps" ? s_gaps : s_twoModes;
        var mixture = Assert.IsType<LocalLevelMixture>(LocalLevelWeighting.Fit(history).Posterior);
        var forecast = Simulate(Forecasters.LocalLevel().Fit(history), 12, Paths, seed: 235, workers: -1);
        double[] firstMonth = [.. Enumerable.Range(0, Paths).Select(i => forecast.GetPath(i)[0])];

        // Take each month from another path. The months keep their ranges and lose what they share.
        double[] mixedTotals =
        [
            .. Enumerable.Range(0, Paths).Select(i =>
                Enumerable.Range(0, 12).Sum(month => forecast.GetPath((i + month) % Paths)[month])),
        ];

        Assert.Equal(0, CountOutsideLimits(firstMonth, mixture.MonthProbability));
        Assert.Equal(0, CountOutsideLimits(forecast.PathTotals, mixture.YearProbability));
        Assert.Equal(8, CountOutsideLimits(mixedTotals, mixture.YearProbability));
    }

    private static SimulatedForecast Simulate(
        AveragedLevelModel model, int horizon, int paths, ulong seed, long run = 0, int workers = 1) =>
        model.Forecast(horizon, paths, seed, run, workers, TestContext.Current.CancellationToken);

    private static int CountOutsideLimits(IReadOnlyList<double> sample, Func<double, double> cumulative)
    {
        double[] probabilities = [0.005, 0.025, 0.05, 0.25, 0.75, 0.95, 0.975, 0.995];
        var tail = 0.01 / probabilities.Length / 2;

        return probabilities.Count(probability =>
        {
            var quantile = Quantile(cumulative, probability);
            var count = sample.Count(value => value <= quantile);
            var binomial = new BinomialDistribution(sample.Count, probability);

            return binomial.CumulativeProbability(count) <= tail || binomial.UpperProbability(count - 1) <= tail;
        });
    }

    private static double Quantile(Func<double, double> cumulative, double probability)
    {
        var (lower, upper) = (-1e6, 1e6);
        for (var i = 0; i < 80; i++)
        {
            var middle = 0.5 * (lower + upper);
            (lower, upper) = cumulative(middle) < probability ? (middle, upper) : (lower, middle);
        }

        return upper;
    }

    [Fact]
    public void WorkersCannotChangeAReplay()
    {
        var model = Forecasters.LocalLevel().Fit(s_gaps);
        var expected = Simulate(model, 5, 1_000, seed: 42, run: 3);

        foreach (var workers in (int[])[1, 2, 7, -1])
        {
            var actual = Simulate(model, 5, 1_000, seed: 42, run: 3, workers: workers);
            for (var i = 0; i < 1_000; i++)
            {
                Assert.True(expected.GetPath(i).SequenceEqual(actual.GetPath(i)));
            }

            Assert.Equal(expected.PathTotals, actual.PathTotals);
            Assert.Equal(expected.Total.GetInterval(0.9), actual.Total.GetInterval(0.9));
        }

        // A second fit of the same history gives the same paths.
        Assert.Equal(expected.PathTotals, Simulate(Forecasters.LocalLevel().Fit(s_gaps), 5, 1_000, seed: 42, run: 3).PathTotals);
    }

    /// <summary>Repeats single paths, the last one first, from the documented layout of a stream.</summary>
    [Fact]
    public void EachPathReplaysAloneFromItsRunAndNumber()
    {
        var mixture = Assert.IsType<LocalLevelMixture>(LocalLevelWeighting.Fit(s_twoModes).Posterior);
        var model = Forecasters.LocalLevel().Fit(s_twoModes);
        foreach (var run in (long[])[uint.MaxValue, 1, 0])
        {
            var forecast = Simulate(model, 4, 50, seed: 0xFF12_3456_789A_BCDE, run);
            for (var path = 49; path >= 0; path--)
            {
                var random = PhiloxStreams.Create(0xFF12_3456_789A_BCDE, RandomStreamOperation.NumericsForecast, run, path);
                var draw = mixture.Draw(random.NextDouble(), new ChiSquaredDistribution(8).Sample(random));
                var level = draw.Level + (Math.Sqrt(draw.Variance) * NormalDistribution.Standard.Sample(random));
                foreach (var value in forecast.GetPath(path))
                {
                    level += Math.Sqrt(draw.LevelVariance) * NormalDistribution.Standard.Sample(random);
                    var reading = level + (Math.Sqrt(draw.MeasurementVariance) * NormalDistribution.Standard.Sample(random));
                    Assert.Equal(reading, value, 1e-11);
                }
            }
        }
    }

    [Fact]
    public void ALargerForecastKeepsTheValuesOfASmallerOne()
    {
        var model = Forecasters.LocalLevel().Fit(s_gaps);
        var small = Simulate(model, 3, 20, seed: 1);
        var large = Simulate(model, 40, 70, seed: 1);

        for (var i = 0; i < small.PathCount; i++)
        {
            Assert.True(small.GetPath(i).SequenceEqual(large.GetPath(i)[..3]));
        }

        Assert.DoesNotContain(small.PathTotals[0], Simulate(model, 3, 20, seed: 2).PathTotals);
        Assert.DoesNotContain(small.PathTotals[0], Simulate(model, 3, 20, seed: 1, run: 1).PathTotals);
        Assert.Equal(20, small.PathTotals.Distinct().Count());
    }

    [Fact]
    public void TheTotalComesFromWholePaths()
    {
        var forecast = Simulate(Forecasters.LocalLevel().Fit(s_gaps), 12, 2_001, seed: 5);

        Assert.Equal(12, forecast.Horizon);
        Assert.Equal(2_001, forecast.PathCount);
        for (var i = 0; i < forecast.PathCount; i++)
        {
            Assert.Equal(12, forecast.GetPath(i).Length);
            Assert.Equal(forecast.GetPath(i).ToArray().Sum(), forecast.PathTotals[i], 1e-10);
        }

        // Of 2,001 sorted totals, the 101st and the 1,901st have 5% of the steps between paths on their outer side.
        double[] sorted = [.. forecast.PathTotals.Order()];
        Assert.True(forecast.Total.TryGetInterval(0.9, out var total));
        Assert.Equal(sorted[100], total.Lower, 1e-10);
        Assert.Equal(sorted[1900], total.Upper, 1e-10);
        Assert.Equal(forecast.PathTotals.Average(), forecast.Total.Point, 1e-10);
        Assert.Equal(forecast.Periods.Sum(p => p.Point), forecast.Total.Point, 1e-10);

        double[] third = [.. Enumerable.Range(0, forecast.PathCount).Select(i => forecast.GetPath(i)[2]).Order()];
        var month = forecast.Periods[2].GetInterval(0.9);
        Assert.Equal(third[100], month.Lower, 1e-10);
        Assert.Equal(third[1900], month.Upper, 1e-10);

        // Adding the monthly limits would be too wide.
        var monthly = forecast.Periods.Select(p => p.GetInterval(0.9)).ToArray();
        Assert.True(monthly.Sum(p => p.Upper - p.Lower) > 1.1 * (total.Upper - total.Lower));
    }

    [Fact]
    public void TheModelReportsTheAverageAndTheBestSetting()
    {
        var model = Forecasters.LocalLevel().Fit(s_twoModes);
        var average = model.Average;
        var best = model.GetBestSetting();

        Assert.True(model.IsStable);
        Assert.Same(model.Rounds[^1], average);
        Assert.Equal([.. model.Rounds.Select((_, i) => 128 << i)], model.Rounds.Select(r => r.SettingCount));
        Assert.InRange(average.EffectiveCount, 0.1 * average.SettingCount, average.SettingCount);
        Assert.InRange(average.LargestWeight, 1.0 / average.SettingCount, 0.02);

        // The independent integration in LocalLevelWeightingTests gives these.
        Assert.Equal(0.49152102693983, average.Gain, 2e-4);
        Assert.Equal(12.848756464817, average.LevelVariance, 0.002 * 12.848756464817);
        Assert.Equal(18.576402069919, average.MeasurementVariance, 0.002 * 18.576402069919);
        Assert.Equal(-1.0927219061605, average.Level, 0.011);

        // The fixed method gives the same forecast at the variances of the best setting.
        var direct = Forecasters.LocalLevel(best.LevelVariance, best.MeasurementVariance).Fit(s_twoModes).Forecast(12);
        var chosen = best.Model.Forecast(12);
        Assert.Equal(direct.Total.Point, chosen.Total.Point);
        Assert.Equal(direct.Total.GetInterval(0.9), chosen.Total.GetInterval(0.9));
        Assert.True(Math.Abs(best.Gain - average.Gain) > 0.05);
        Assert.True(double.IsFinite(best.LogLikelihood));
    }

    [Fact]
    public void AnUnstableAverageGivesNoForecastAndNoSubstitute()
    {
        var method = new AveragedLevelForecaster(maxSettings: 256);
        var model = method.Fit(s_gaps);

        Assert.False(model.IsStable);
        Assert.Equal(256, model.Average.SettingCount);
        var error = Assert.Throws<InvalidOperationException>(() => model.Forecast(12));
        Assert.Contains("did not settle after 256 settings", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Simulate(model, 12, 100, seed: 1));

        // The best setting stays available to a caller who asks for it by name.
        Assert.InRange(model.GetBestSetting().Gain, 0, 1);
        var series = Series.Create([.. Enumerable.Range(0, 12).Select(i => (double)(i * i % 7))]);
        Assert.Throws<InvalidOperationException>(() => Backtest.Run(method, series, horizon: 2, origins: 1, season: 1));
    }

    [Fact]
    public void ArgumentsAreCheckedBeforeAnyPathIsDrawn()
    {
        var method = Forecasters.LocalLevel();
        Assert.Throws<ArgumentException>("history", () => method.Fit([1, 2, Missing, 3]));
        Assert.Throws<ArgumentException>("history", () => method.Fit([1, 2, 3, 4, double.PositiveInfinity]));
        Assert.Throws<InvalidOperationException>(() => method.Fit([2, 2, 2, 2, 2]));

        var model = method.Fit(s_gaps);
        Assert.Throws<ArgumentOutOfRangeException>("horizon", () => model.Forecast(0));
        Assert.Throws<ArgumentOutOfRangeException>("horizon", () => Simulate(model, 0, 10, seed: 1));
        Assert.Throws<ArgumentOutOfRangeException>("paths", () => Simulate(model, 1, 0, seed: 1));
        Assert.Throws<ArgumentOutOfRangeException>("run", () => Simulate(model, 1, 1, seed: 1, run: -1));
        Assert.Throws<ArgumentOutOfRangeException>("run", () => Simulate(model, 1, 1, seed: 1, run: 1L + uint.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(
            "maxDegreeOfParallelism", () => Simulate(model, 1, 1, seed: 1, workers: 0));
        Assert.Throws<OverflowException>(() => Simulate(model, int.MaxValue, int.MaxValue, seed: 1));
        Assert.Throws<OverflowException>(() => Simulate(model, int.MaxValue, 1, seed: 1));
        Assert.Throws<OperationCanceledException>(
            () => model.Forecast(1, 1, seed: 1, cancellationToken: new CancellationToken(canceled: true)));

        var forecast = Simulate(model, 3, 1, seed: 1);
        var last = forecast.GetPath(0)[^1];
        Assert.Equal((last, last), forecast.Periods[^1].GetInterval(0.5));
        Assert.Equal((forecast.PathTotals[0], forecast.PathTotals[0]), forecast.Total.GetInterval(0.5));
        Assert.Throws<ArgumentOutOfRangeException>("path", () => forecast.GetPath(-1).Length);
        Assert.Throws<ArgumentOutOfRangeException>("path", () => forecast.GetPath(1).Length);
        Assert.Throws<ArgumentOutOfRangeException>("level", () => forecast.Total.GetInterval(1));
    }

    [Fact]
    public void ATokenAlreadyCanceledSkipsThePathArrays()
    {
        var model = Forecasters.LocalLevel().Fit(s_gaps);
        var token = new CancellationToken(canceled: true);
        const int Paths = 10_000;

        var bytes = AllocationCounter.Allocated(() =>
            Assert.Throws<OperationCanceledException>(() => model.Forecast(12, Paths, seed: 1, cancellationToken: token)));

        // The smallest array has a total for each path. Do not compare two counts, because the exception takes fewer bytes once
        // the runtime has compiled its code again.
        Assert.True(bytes < Paths * sizeof(double));
    }

    [Fact]
    public void IntervalsReuseStorageForThePaths()
    {
        var forecast = Simulate(Forecasters.LocalLevel().Fit(s_gaps), 3, 2_000, seed: 5);
        var period = forecast.Periods[^1];
        var total = forecast.Total;
        var bytes = AllocationCounter.Allocated(() =>
        {
            period.GetInterval(0.9);
            total.GetInterval(0.9);
            return forecast;
        });

        Assert.True(bytes < forecast.PathCount * sizeof(double));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void EachSimulatedReadingRoundsAfterAddingTheCommonOffset(int sign)
    {
        // The original readings are integers. The shift is exact, but the filtered level need not be an integer.
        var offset = Math.ScaleB(sign, 52);
        var history = Array.ConvertAll(s_gaps, x => offset + x);
        var centered = Simulate(Forecasters.LocalLevel().Fit(s_gaps), 6, 200, seed: 9);
        var shifted = Simulate(Forecasters.LocalLevel().Fit(history), 6, 200, seed: 9);
        for (var i = 0; i < centered.PathCount; i++)
        {
            for (var j = 0; j < centered.Horizon; j++)
            {
                Assert.Equal(offset + centered.GetPath(i)[j], shifted.GetPath(i)[j]);
            }
        }
    }

    [Fact]
    public void ChangingTheUnitChangesEachPathByTheSameFactor()
    {
        var expected = Simulate(Forecasters.LocalLevel().Fit(s_gaps), 6, 200, seed: 9);
        foreach (var exponent in (int[])[-400, 400])
        {
            var history = Array.ConvertAll(s_gaps, x => Math.ScaleB(x, exponent));
            var actual = Simulate(Forecasters.LocalLevel().Fit(history), 6, 200, seed: 9);

            Assert.Equal(expected.PathTotals.Select(x => Math.ScaleB(x, exponent)), actual.PathTotals);
            Assert.Equal(Math.ScaleB(expected.Total.Point, exponent), actual.Total.Point);
        }
    }

    [Fact]
    public void ABacktestCannotSeeTheMonthsItHoldsOut()
    {
        const int Origins = 2;
        const int Horizon = 2;
        double[] values = [5, 7, 6, 9, 8, 8, 11, 10, 9, 12];
        var before = Backtest.Run(Forecasters.LocalLevel(), Series.Create(values), Horizon, Origins, season: 1);
        Assert.Equal("Local level (averaged)", before.Method.Name);

        for (var origin = 0; origin < Origins; origin++)
        {
            // Change every month after this starting point.
            var length = before.Method.Total.Predictions[origin].HistoryLength;
            double[] changed = [.. values.Select((value, i) => i < length ? value : -40 * value)];
            var after = Backtest.Run(Forecasters.LocalLevel(), Series.Create(changed), Horizon, Origins, season: 1);
            for (var i = 0; i < Origins; i++)
            {
                AssertSame(i <= origin, before.Method.Total.Predictions[i], after.Method.Total.Predictions[i]);
                foreach (var (b, a) in before.Method.Periods.Zip(after.Method.Periods))
                {
                    AssertSame(i <= origin, b.Predictions[i], a.Predictions[i]);
                }
            }
        }

        // Each forecast is the one that a caller would get from the earlier months alone.
        var first = before.Method.Total.Predictions[0];
        var direct = Simulate(Forecasters.LocalLevel().Fit(values.AsSpan(0, first.HistoryLength)), Horizon, 10_000, seed: 0);
        Assert.Equal(direct.Total.Point, first.Point);
        Assert.Equal(direct.Total.GetInterval(0.9), (first.Lower, first.Upper));

        static void AssertSame(bool same, BacktestPrediction before, BacktestPrediction after) =>
            Assert.Equal(same, (before.Point, before.Lower, before.Upper) == (after.Point, after.Lower, after.Upper));
    }
}
