// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Forecasting.StateSpace;

namespace Axiotypic.Statistics.Forecasting;

public sealed class StructuralForecastTests
{
    // Both were set before the first comparison. The generator requires its two calculations to agree to the first.
    private const double Tolerance = 1e-9;
    private const double SmallTolerance = 1e-12;
    private const double Normal95 = 1.6448536269514722;

    private static readonly JsonElement s_cases = ReferenceFile.Load("structural.json").GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Names))]
    public void TheForecastAndTheLikelihoodMatchTheReference(string name)
    {
        var expected = ReferenceFile.Find(s_cases, name);
        var history = Readings(expected);
        var tolerance = name == "small_season" ? SmallTolerance : Tolerance;
        var fit = Assert.IsType<StructuralModel>(Create(expected).Fit(history));

        // The reference starts at the first row. A gap there scales an unknown slope by the damping of each row.
        var damping = expected.GetProperty("damping");
        var gap = Array.FindIndex(history, double.IsFinite);
        var shift = damping.ValueKind == JsonValueKind.Null ? 0 : -gap * Math.Log(damping.GetDouble());
        AssertClose(expected.GetProperty("logLikelihood").GetDouble() - shift, fit.LogLikelihood, tolerance);

        var points = ReferenceFile.Doubles(expected.GetProperty("points"));
        var variances = ReferenceFile.Doubles(expected.GetProperty("pointVariances"));
        var forecast = fit.Forecast(points.Length);
        for (var i = 0; i < points.Length; i++)
        {
            AssertClose(points[i], forecast.Periods[i].Point, tolerance);
            AssertClose(variances[i], Variance(forecast.Periods[i]), tolerance);
        }

        AssertClose(expected.GetProperty("total").GetDouble(), forecast.Total.Point, tolerance);
        AssertClose(expected.GetProperty("totalVariance").GetDouble(), Variance(forecast.Total), tolerance);
    }

    [Fact]
    public void ALineThroughTwoReadingsMatchesTheHandCalculation()
    {
        // The line is 1, 2. The value h ahead is 2 + h, from (1 + h) times the last reading less h times the first.
        var fit = Assert.IsType<StructuralModel>(Forecasters.Structural(Trend.Linear, 1, 0, 1).Fit([1, 2]));
        var forecast = fit.Forecast(2);

        Assert.Equal(-Math.Log(2 * Math.PI), fit.LogLikelihood, SmallTolerance);
        Assert.Equal([3.0, 4.0], forecast.Periods.Select(p => p.Point), (a, b) => Math.Abs(a - b) <= SmallTolerance);
        Assert.Equal(7, forecast.Total.Point, SmallTolerance);
        Assert.Equal(4 + 1 + 1, Variance(forecast.Periods[0]), SmallTolerance);
        Assert.Equal(9 + 4 + 1, Variance(forecast.Periods[1]), SmallTolerance);
        Assert.Equal(25 + 9 + 2, Variance(forecast.Total), SmallTolerance);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(double.Epsilon)]
    public void OppositeLevelAndSlopeErrorsCanLeaveANarrowRange(double variance)
    {
        // The errors are z and -z. Two periods ahead the error is z - (1 + damping) z.
        // Squaring 1 + damping in a double loses the last term, which is the entire forecast variance.
        var damping = Math.ScaleB(1, -27);
        var state = FilterState.Create([0, 0], new([variance, -variance, -variance, variance], [2, 2]));
        var model = new StructuralModel(state, 0, default, default, hasSlope: true, damping, season: 1);

        var (lower, upper) = model.Forecast(2).Periods[1].GetInterval(0.9);

        var error = damping * Math.Sqrt(variance);
        Assert.Equal(-Normal95, lower / error, SmallTolerance);
        Assert.Equal(Normal95, upper / error, SmallTolerance);
    }

    [Fact]
    public void ASeasonThatNeverChangesRepeatsTheMeanOfEachPart()
    {
        // Each part has its own mean, of two readings with variance 1.
        var forecast = Forecasters.Structural(Trend.None, 3, 0, 1).Fit([1, 5, 9, 3, 5, 10]).Forecast(6);
        double[] expected = [2, 5, 9.5, 2, 5, 9.5];

        Assert.All(forecast.Periods, (period, i) =>
        {
            Assert.Equal(expected[i], period.Point, SmallTolerance);
            Assert.Equal(1.5, Variance(period), SmallTolerance);
        });
        Assert.Equal((3 * 4 * 0.5) + 6, Variance(forecast.Total), SmallTolerance);
    }

    [Fact]
    public void WithoutATrendAndASeasonTheResultIsExactlyTheLevel()
    {
        double[] history = [double.NaN, 10, double.NaN, double.NaN, 14, 9, 1e9, double.NaN];
        var expected = Assert.IsType<LocalLevelModel>(Forecasters.LocalLevel(0.5, 1.3).Fit(history));
        var actual = Assert.IsType<LocalLevelModel>(Forecasters.Structural(Trend.None, 1, 0.5, 1.3).Fit(history));

        Assert.Equal(expected.LogLikelihood, actual.LogLikelihood);
        Assert.Equal(Ends(expected.Forecast(12)), Ends(actual.Forecast(12)));
    }

    [Theory]
    [InlineData(Trend.Linear, 1.0)]
    [InlineData(Trend.Damped, 0.8)]
    public void RowsBeforeTheFirstReadingHaveNoEffect(Trend trend, double damping)
    {
        var history = Simulated(20, 4);
        history[2] = history[7] = double.NaN;
        var method = Forecasters.Structural(trend, 4, 0.5, 1, 0.1, 0.2, damping);
        var expected = Assert.IsType<StructuralModel>(method.Fit(history));
        var actual = Assert.IsType<StructuralModel>(method.Fit([double.NaN, double.NaN, double.NaN, .. history]));

        Assert.Equal(expected.LogLikelihood, actual.LogLikelihood);
        Assert.Equal(Ends(expected.Forecast(8)), Ends(actual.Forecast(8)));
    }

    [Theory]
    [InlineData(300)]
    [InlineData(-300)]
    public void AChangeOfUnitChangesOnlyTheUnitOfTheResult(int exponent)
    {
        var history = Simulated(20, 4);
        var expected = Assert.IsType<StructuralModel>(Method(0).Fit(history));
        var scaled = Assert.IsType<StructuralModel>(Method(exponent).Fit(
            Array.ConvertAll(history, value => Math.ScaleB(value, exponent))));

        // The 5 readings that settle the start have no unit in the likelihood.
        AssertClose(expected.LogLikelihood - 15 * exponent * Math.Log(2), scaled.LogLikelihood, SmallTolerance);
        Assert.Equal(Array.ConvertAll(Ends(expected.Forecast(8)), value => Math.ScaleB(value, exponent)),
            Ends(scaled.Forecast(8)));

        static Forecaster Method(int e) => Forecasters.Structural(Trend.Linear, 4, Math.ScaleB(0.5, 2 * e),
            Math.ScaleB(1, 2 * e), Math.ScaleB(0.1, 2 * e), Math.ScaleB(0.2, 2 * e));
    }

    [Fact]
    public void ASeasonThatNeverChangesFitsWhateverTheOtherVariances()
    {
        // Before each part has a reading, some errors are exactly zero. Rounding must not make them impossible.
        for (var seed = 0; seed < 60; seed++)
        {
            var random = new Philox(seed);
            var history = Simulated(40, 12, seed);
            for (var i = 0; i < history.Length; i++)
            {
                history[i] = random.NextDouble() < 0.1 ? double.NaN : history[i];
            }

            if (Enumerable.Range(0, 12).Any(part => !history.Where((v, i) => i % 12 == part && !double.IsNaN(v)).Any()))
            {
                continue;
            }

            var method = Forecasters.Structural(Trend.Damped, 12, random.NextDouble(), random.NextDouble(),
                random.NextDouble(), 0, 0.5 + 0.49 * random.NextDouble());
            Assert.True(double.IsFinite(method.Fit(history).Forecast(12).Total.GetInterval(0.9).Upper), $"seed {seed}");
        }
    }

    [Theory]
    [InlineData(Trend.None, 12, 11, "A season of 12 needs at least 12 known values, one in each part of the season. The history has 11.")]
    [InlineData(Trend.Linear, 12, 12, "A season of 12 with a trend needs at least 13 known values, one in each part of the season and a second in at least one part. The history has 12.")]
    [InlineData(Trend.Damped, 1, 1, "A trend needs at least 2 known values, and the history has 1.")]
    [InlineData(Trend.Linear, 1, 0, "A trend needs at least 2 known values, and the history has 0.")]
    public void TooLittleHistorySaysHowMuchIsNeeded(Trend trend, int season, int length, string message)
    {
        var method = Forecasters.Structural(trend, season, 1, 1, damping: trend == Trend.Damped ? 0.9 : 1);
        var exception = Assert.Throws<ArgumentException>("history", () => method.Fit(Simulated(length, 12)));

        Assert.StartsWith(message, exception.Message, StringComparison.Ordinal);
        _ = method.Fit(Simulated(length + 2, 12));
    }

    [Fact]
    public void AMonthThatIsAlwaysMissingIsTooLittleHistory()
    {
        var history = Simulated(36, 12);
        history[4] = history[16] = history[28] = double.NaN;
        var exception = Assert.Throws<ArgumentException>("history",
            () => Forecasters.Structural(Trend.Linear, 12, 1, 1).Fit(history));

        Assert.Contains("The history has 33, and 1 of the parts has none.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AHugeSeasonIsRefusedBeforeItNeedsMemory()
    {
        var method = Forecasters.Structural(Trend.Linear, int.MaxValue, 1, 1);

        Assert.Throws<ArgumentException>("history", () => method.Fit([1, 2, 3]));
    }

    [Fact]
    public void AFullSeasonCanStillNeedAnImpossibleStateMatrix()
    {
        // The level, the seasonal effects and the last change need 65,536 entries. Their square wraps to zero.
        const int Season = 65_534;
        var method = Forecasters.Structural(Trend.None, Season, 1, 1);

        Assert.Throws<OverflowException>(() => method.Fit(new double[Season]));
        Assert.Throws<OverflowException>(() => new StructuralEstimation(new double[Season + 3], Trend.None, Season));
    }

    [Fact]
    public void FindingAnUnknownCanOverflowBeforeTheForecast()
    {
        // The last reading differs from the second by (0.1 + 0.01) times the starting slope.
        var method = Forecasters.Structural(Trend.Damped, 2, 0, 0, damping: 0.1);

        var exception = Assert.Throws<OverflowException>(() => method.Fit([0, 0, double.NaN, double.MaxValue]));
        Assert.Contains("row 3", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ChangingUnitsCannotTurnANoisyReadingIntoAnExactOne()
    {
        var method = Forecasters.Structural(Trend.Linear, 1, double.MaxValue, double.Epsilon);

        Assert.Throws<ArithmeticException>(() => method.Fit([0, 1]));
    }

    [Fact]
    public void ASlopeThatFadesBeforeTheSeasonRepeatsIsRefused()
    {
        // The first repeat is month 11, where the slope moves the difference by about 1e-11.
        var history = Simulated(24, 12);
        history.AsSpan(12, 11).Fill(double.NaN);

        Assert.Throws<ArithmeticException>(
            () => Forecasters.Structural(Trend.Damped, 12, 1, 1, damping: 0.1).Fit(history));
        _ = Forecasters.Structural(Trend.Damped, 12, 1, 1, damping: 0.9).Fit(history);
    }

    [Fact]
    public void AReadingThatIsCertainIsRefused() => Assert.Throws<InvalidOperationException>(
        () => Forecasters.Structural(Trend.Linear, 1, 0, 0).Fit([1, 2, 3]));

    [Fact]
    public void SettingsThatDoNotFitTheModelAreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>("trend", () => Forecasters.Structural((Trend)3, 12, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("season", () => Forecasters.Structural(Trend.None, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("levelVariance", () => Forecasters.Structural(Trend.None, 1, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(
            "measurementVariance", () => Forecasters.Structural(Trend.None, 1, 1, double.NaN));
        Assert.Throws<ArgumentException>("trendVariance", () => Forecasters.Structural(Trend.None, 12, 1, 1, 1));
        Assert.Throws<ArgumentException>("seasonVariance", () => Forecasters.Structural(Trend.Linear, 1, 1, 1, 1, 1));
        Assert.Throws<ArgumentException>("damping", () => Forecasters.Structural(Trend.Linear, 1, 1, 1, damping: 0.9));
        foreach (var damping in new[] { 0, 1, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                "damping", () => Forecasters.Structural(Trend.Damped, 1, 1, 1, damping: damping));
        }
    }

    [Fact]
    public void ABacktestUsesOnlyThePast()
    {
        var values = Simulated(40, 4);
        var method = Forecasters.Structural(Trend.Damped, 4, 0.5, 1, 0.1, 0.2, 0.9);
        var before = Backtest.Run(method, Series.Create(values), horizon: 4, origins: 3, season: 4);
        values[^1] += 1000;
        var after = Backtest.Run(method, Series.Create(values), horizon: 4, origins: 3, season: 4);

        Assert.Equal("Level, damped trend and season (4)", before.Method.Name);
        Assert.Equal(before.Method.Total.Predictions.Select(p => p.Point), after.Method.Total.Predictions.Select(p => p.Point));
        Assert.NotEqual(before.Method.Total.MeanAbsoluteError, after.Method.Total.MeanAbsoluteError);
    }

    private static Forecaster Create(JsonElement expected)
    {
        var variances = expected.GetProperty("variances");
        var damping = expected.GetProperty("damping");
        var trend = damping.ValueKind == JsonValueKind.Null ? Trend.None
            : damping.GetDouble() == 1 ? Trend.Linear : Trend.Damped;
        return Forecasters.Structural(trend, expected.GetProperty("season").GetInt32(), Get("level"), Get("measurement"),
            Get("slope"), Get("season"), trend == Trend.Damped ? damping.GetDouble() : 1);

        double Get(string part) => variances.GetProperty(part).GetDouble();
    }

    private static double[] Readings(JsonElement expected) =>
    [
        .. expected.GetProperty("history").EnumerateArray()
            .Select(v => v.ValueKind == JsonValueKind.Null ? double.NaN : v.GetDouble()),
    ];

    private static double[] Simulated(int length, int season, int seed = 235)
    {
        var noise = RandomNumbers.Normal(new Philox(seed), length);
        return [.. noise.Select((value, i) => 50 + 0.5 * i + i % season + value)];
    }

    private static double[] Ends(Forecast forecast) =>
    [
        .. forecast.Periods.Append(forecast.Total).SelectMany(value =>
        {
            var (lower, upper) = value.GetInterval(0.9);
            return new[] { value.Point, lower, upper };
        }),
    ];

    private static double Variance(ForecastValue value)
    {
        var (lower, upper) = value.GetInterval(0.9);
        var error = (upper - lower) / (2 * Normal95);
        return error * error;
    }

    private static void AssertClose(double expected, double actual, double tolerance) =>
        Assert.Equal(expected, actual, tolerance * Math.Max(1, Math.Abs(expected)));
}
