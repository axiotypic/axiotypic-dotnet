// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Checks the fast calculation of one setting against the exact filter and the 60-digit reference.</summary>
public sealed class StructuralRegressionTests
{
    // Set before the comparison, for the log likelihood at the fitted scale. With the scale fixed at one, on a series that it
    // does not suit, the log likelihood was near -1e6 and the error reached 2.8e-8. Nothing uses such a scale.
    private const double Tolerance = 1e-8;

    private static readonly JsonElement s_cases = ReferenceFile.Load("structural.json").GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    [Fact]
    public void TooManyReadingsForTheCovarianceAreRefused()
    {
        // One fewer contrast than readings. Squaring 65,536 as an int would give zero.
        Assert.Throws<OverflowException>(() => new StructuralRegression(new double[65_537], hasSlope: true, 1));
    }

    [Fact]
    public void MissingPeriodsAfterTheLastReadingDoNotChangeTheLikelihood()
    {
        // The readings need a small covariance, but a square of the whole history would not fit in an array.
        double[] readings = [1, 2, 2, 4, 6];
        var history = new double[65_536];
        readings.CopyTo(history, 0);
        history.AsSpan(readings.Length).Fill(double.NaN);
        var setting = new StructuralSetting(0.1, 0.01, 0, 0.9);
        var filter = new StructuralForecaster(Trend.Damped, 1, setting.GetVariances(1), setting.Damping).Filter(readings);
        var regression = new StructuralRegression(history, hasSlope: true, 1);
        var evidence = regression.Evaluate(setting);

        Assert.Equal(filter.LogLikelihood, LogLikelihood(evidence, readings.Length, regression.DegreesOfFreedom, 1), Tolerance);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void TheLikelihoodAndTheForecastsMatchTheReference(string name)
    {
        var expected = ReferenceFile.Find(s_cases, name);
        double[] history =
        [
            .. expected.GetProperty("history").EnumerateArray()
                .Select(v => v.ValueKind == JsonValueKind.Null ? double.NaN : v.GetDouble()),
        ];
        var gap = Array.FindIndex(history, double.IsFinite);
        var variances = expected.GetProperty("variances");
        var season = expected.GetProperty("season").GetInt32();
        var damping = expected.GetProperty("damping");
        var hasSlope = damping.ValueKind != JsonValueKind.Null;

        // Solve gain² / (1 - gain) for the ratio of the two variances.
        var ratio = Get("level") / Get("measurement");
        var gain = (Math.Sqrt(ratio * ratio + 4 * ratio) - ratio) / 2;
        var scale = Get("measurement") / (1 - gain);
        var share = hasSlope ? damping.GetDouble() : 1;
        var setting = new StructuralSetting(gain, Math.Sqrt(Get("slope") / scale), Math.Sqrt(Get("season") / scale), share);
        var regression = new StructuralRegression(history[gap..], hasSlope, season);
        var evidence = regression.Evaluate(setting);

        var known = history.Count(double.IsFinite);
        var likelihood = LogLikelihood(evidence, known, regression.DegreesOfFreedom, scale);
        Assert.Equal(expected.GetProperty("logLikelihood").GetDouble() + gap * Math.Log(share), likelihood, Tolerance);
        AssertClose(expected.GetProperty("points")[0].GetDouble(), evidence.Month);
        AssertClose(expected.GetProperty("pointVariances")[0].GetDouble(), scale * evidence.MonthVariance);
        AssertClose(expected.GetProperty("total").GetDouble(), evidence.Year);
        AssertClose(expected.GetProperty("totalVariance").GetDouble(), scale * evidence.YearVariance);

        double Get(string part) => variances.GetProperty(part).GetDouble();
        static void AssertClose(double expected, double actual) =>
            Assert.Equal(expected, actual, Tolerance * Math.Max(1, Math.Abs(expected)));
    }

    // Each case takes every nth of 720 settings. No n shares a factor with the numbers of values that they combine.
    [Theory]
    [InlineData(16, 23)]
    [InlineData(60, 53)]
    public void CornersOfTheRangeMatchTheFilter(int months, int every) => CheckCorners(months, every);

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(16, 1)]
    [InlineData(36, 1)]
    [InlineData(60, 7)]
    [InlineData(240, 23)]
    [InlineData(480, 47)]
    public void MoreCornersOfTheRangeMatchTheFilter(int months, int every) => CheckCorners(months, every);

    private static void CheckCorners(int months, int every)
    {
        // The two kinds of contrast change over where the squared gain plus twice the slope is 0.05.
        double[] gains = [0, 1e-6, 0.05, 0.22, 0.23, 0.6, 1 - 1e-6, 1];
        double[] slopes = [0, 1e-6, 0.024, 0.026, 0.2];
        double[] seasons = [0, 1e-6, 0.5];
        var index = 0;
        foreach (var damping in new[] { 0.8, 0.98, 1.0 })
        {
            foreach (var missing in new[] { false, true })
            {
                var history = Simulated(months, missing);
                var regression = new StructuralRegression(history, hasSlope: true, 12);
                var known = history.Count(double.IsFinite);
                foreach (var setting in from gain in gains
                                        from slope in slopes
                                        from season in seasons
                                        select new StructuralSetting(gain, slope, season, damping))
                {
                    if (index++ % every != 0)
                    {
                        continue;
                    }

                    var evidence = regression.Evaluate(setting);
                    var scale = evidence.Squares / regression.DegreesOfFreedom;
                    var filter = new StructuralForecaster(damping == 1 ? Trend.Linear : Trend.Damped, 12,
                        setting.GetVariances(scale), damping).Filter(history);
                    var about = $"{setting}, {months} months, missing {missing}";
                    var actual = LogLikelihood(evidence, known, regression.DegreesOfFreedom, scale);
                    Assert.True(Math.Abs(filter.LogLikelihood - actual) <= Tolerance, $"{about}: {filter.LogLikelihood} {actual}");

                    var forecast = filter.Forecast(StructuralRegression.YearLength);
                    CheckForecast(forecast.Periods[0], evidence.Month, scale * evidence.MonthVariance, about);
                    CheckForecast(forecast.Total, evidence.Year, scale * evidence.YearVariance, about);
                }
            }
        }
    }

    private static void CheckForecast(ForecastValue expected, double mean, double variance, string about)
    {
        var (lower, upper) = expected.GetInterval(0.9);
        var error = (upper - lower) / (2 * 1.6448536269514722);
        Assert.True(Math.Abs(expected.Point - mean) <= Tolerance * error, $"{about}: {expected.Point} {mean}");
        Assert.True(Math.Abs(error - Math.Sqrt(variance)) <= Tolerance * error, $"{about}: {error} {Math.Sqrt(variance)}");
    }

    // ReferenceValues/README.md says how the values were calculated. The filter is not a check here, because it loses accuracy
    // itself after gaps of more than about 40 rows.
    [Theory]
    [InlineData(21, 0, 0, 0, 0.8, -3.9679134908811352, 6.6669109008019883)]
    [InlineData(21, 0.5, 0.1, 0.2, 0.8, -4.574865134303768, 9.3754414045463557)]
    [InlineData(21, 1, 0, 0.5, 0.85, -0.799251814640744, 8.594614330900653)]
    [InlineData(41, 0, 0, 0, 0.8, -12.893655543449523, 6.6669109008019883)]
    [InlineData(41, 0.5, 0.1, 0.2, 0.8, -13.500607186872156, 9.3754414045463557)]
    [InlineData(61, 0, 0, 0, 0.8, -21.819397596017911, 6.6669109008019883)]
    [InlineData(61, 0.5, 0.1, 0.2, 0.8, -22.426349239440544, 9.3754414045463557)]
    [InlineData(61, 1, 0, 0.5, 0.85, -13.800766174462739, 8.594614330900653)]
    public void ALongGapAfterTheFirstReadingKeepsItsDigits(int gap, double gain, double slope, double season, double damping,
        double logDeterminant, double squares)
    {
        var evidence = new StructuralRegression(WithGap(gap), hasSlope: true, 2).Evaluate(new(gain, slope, season, damping));

        Assert.Equal(logDeterminant, evidence.LogDeterminant, Tolerance);
        Assert.Equal(squares, evidence.Squares, Tolerance);
    }

    [Fact]
    public void ALargeSeasonChangesNothingButItself()
    {
        // The starting season fits this whole change, and it cancels over a year. The gap makes the season hard to tell from the
        // slope, so one pass of the regression leaves an error of 5e-7 of the standard error.
        const double Size = 1L << 40;
        var history = WithGap(61);
        var larger = history.Select((value, row) => value + (row % 2 == 0 ? Size : -Size)).ToArray();
        var setting = new StructuralSetting(0.5, 0.1, 0.2, 0.8);
        var expected = new StructuralRegression(history, hasSlope: true, 2).Evaluate(setting);
        var actual = new StructuralRegression(larger, hasSlope: true, 2).Evaluate(setting);

        Assert.Equal(expected.Squares, actual.Squares, Tolerance);
        Assert.Equal(expected.Year, actual.Year, Tolerance * Math.Sqrt(expected.YearVariance));
        Assert.Equal(expected.Month + (history.Length % 2 == 0 ? Size : -Size), actual.Month,
            Tolerance * Math.Sqrt(expected.MonthVariance));
    }

    [Fact]
    public void AGapThatHidesTheSlopeIsRefused()
    {
        var regression = new StructuralRegression(WithGap(81), hasSlope: true, 2);

        Assert.Throws<ArithmeticException>(() => regression.Evaluate(new(0, 0, 0, 0.8)));
        _ = regression.Evaluate(new(0, 0, 0, 0.98));
    }

    // The slope has almost faded when the season first repeats, so its effect hardly differs from that of the season.
    private static double[] WithGap(int gap)
    {
        var history = new double[gap + 9];
        Array.Fill(history, double.NaN);
        history[0] = 10;
        double[] readings = [1, 3, 2, 5, 2];
        for (var i = 0; i < readings.Length; i++)
        {
            history[gap + 2 * i] = readings[i];
        }

        return history;
    }

    [Fact]
    public void ASeasonWithoutATrendMatchesTheFilter()
    {
        var history = Simulated(30, missing: true);
        var regression = new StructuralRegression(history, hasSlope: false, 4);
        foreach (var gain in new[] { 0, 0.1, 0.5, 1 })
        {
            var setting = new StructuralSetting(gain, 0, 0.2, 1);
            var evidence = regression.Evaluate(setting);
            var scale = evidence.Squares / regression.DegreesOfFreedom;
            var filter = new StructuralForecaster(Trend.None, 4, setting.GetVariances(scale), 1).Filter(history);
            Assert.Equal(filter.LogLikelihood,
                LogLikelihood(evidence, history.Count(double.IsFinite), regression.DegreesOfFreedom, scale), Tolerance);
            CheckForecast(filter.Forecast(12).Total, evidence.Year, scale * evidence.YearVariance, $"gain {gain}");
        }
    }

    private static double LogLikelihood(StructuralEvidence evidence, int known, int degreesOfFreedom, double scale) =>
        -0.5 * (known * Math.Log(2 * Math.PI) + evidence.LogDeterminant + degreesOfFreedom * Math.Log(scale)
            + evidence.Squares / scale);

    private static double[] Simulated(int months, bool missing)
    {
        var random = new Philox(235, (uint)months);
        var level = RandomNumbers.Accumulate(RandomNumbers.Normal(random, months));
        var noise = RandomNumbers.Normal(random, months);
        double[] history = [.. level.Select((value, i) => 0.3 * value + noise[i] + 0.2 * i + 3 * (i % 12 == 5 ? 1 : 0))];
        if (missing)
        {
            for (var i = 1; i < months; i++)
            {
                // Keep one reading of each month, and leave a gap of several months.
                if (i >= 13 && (random.NextDouble() < 0.12 || i is > 20 and < 25))
                {
                    history[i] = double.NaN;
                }
            }
        }

        return history;
    }
}
