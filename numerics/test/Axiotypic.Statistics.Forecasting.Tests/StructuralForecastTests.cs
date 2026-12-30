// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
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
    public void ASlopeThatFadesBeforeTheSeasonRepeatsIsRefused()
    {
        // The first repeat is month 11, where the slope moves the difference by about 1e-11.
        var history = Simulated(24, 12);
        history.AsSpan(12, 11).Fill(double.NaN);

        Assert.Throws<ArithmeticException>(
            () => Forecasters.Structural(Trend.Damped, 12, 1, 1, damping: 0.1).Fit(history));
        _ = Forecasters.Structural(Trend.Damped, 12, 1, 1, damping: 0.9).Fit(history);
    }

    // ReferenceValues/README.md says how the values were calculated. A history is refused only if its result would be wrong.
    [Theory]
    [InlineData(11, 0, false, -9.09456541733056, 123.52809434785478, 2918.1216166938292)]
    [InlineData(11, 0.5, false, -10.145354847491427, 135.37982507067378, 5934.9790129992762)]
    [InlineData(21, 0, false, -6.863129904188463, 816.51080688110512, 239404.55819034868)]
    [InlineData(21, 0.5, false, -7.9139193343493303, 961.11529022431298, 560012.15763325641)]
    [InlineData(41, 0, true, -2.400258877904269, 67377.084240761707, 1790138075.3048381)]
    [InlineData(41, 0.5, true, -3.4510483080651363, 80272.510901238532, 4263087676.9712786)]
    [InlineData(51, 0, true, -0.16882336476217198, 627164.06143012865, 155259974053.97332)]
    [InlineData(51, 0.5, true, -1.2196127949230393, 747296.30765177112, 369810371880.53808)]
    [InlineData(61, 0, true, 2.062612148379925, 5840586.5497522994, 13466565273631.998)]
    [InlineData(61, 0.5, true, 1.0118227182190577, 6959439.5048467443, 32076369565925.363)]
    [InlineData(71, 0, true, 4.294047661522022, 54394367.093576658, 1168037500234337.0)]
    [InlineData(71, 0.5, true, 3.2432582313611547, 64814531.467763239, 2785182597232074.5)]
    public void ALongGapGivesAnAccurateResultOrNone(int gap, double gain, bool refused, double logLikelihood, double total,
        double totalVariance)
    {
        // The slope has almost faded when the season first repeats, and the first part of the season never returns.
        var history = new double[gap + 9];
        Array.Fill(history, double.NaN);
        history[0] = 10;
        double[] readings = [1, 3, 2, 5, 2];
        for (var i = 0; i < readings.Length; i++)
        {
            history[gap + 2 * i] = readings[i];
        }

        var changes = gain == 0 ? 0 : 1;
        var method = Forecasters.Structural(Trend.Damped, 2, gain * gain, 1 - gain, 0.01 * changes, 0.04 * changes, 0.8);
        StructuralModel fit;
        try
        {
            fit = (StructuralModel)method.Fit(history);
        }
        catch (ArithmeticException exception)
        {
            Assert.True(refused, exception.Message);
            Assert.Contains("Leave out the rows before the gap", exception.Message, StringComparison.Ordinal);
            return;
        }

        AssertClose(logLikelihood, fit.LogLikelihood, Tolerance);
        var forecast = fit.Forecast(6);
        AssertClose(total, forecast.Total.Point, Tolerance);
        AssertClose(totalVariance, Variance(forecast.Total), Tolerance);
        Assert.False(refused);
    }

    // ReferenceValues/README.md says how the values were calculated.
    [Theory]
    [InlineData(0.74, -29.9226532738223774, 40.5558730001681632, 47.3050480768702037)]
    [InlineData(0.95, -31.0860042127778916, 45.974719267941139, 70.9606565774489558)]
    public void ASeasonOfFourAfterAGapIsAccurate(double damping, double logLikelihood, double total, double totalVariance)
    {
        var fit = (StructuralModel)Quarters(damping).Fit(QuartersAfterGap);
        var forecast = fit.Forecast(6).Total;

        AssertClose(logLikelihood, fit.LogLikelihood, Tolerance);
        AssertClose(total, forecast.Point, Tolerance);
        AssertClose(totalVariance, Variance(forecast), Tolerance);
    }

    [Fact]
    public void ARefusalAfterAGapGivesTheRemedies()
    {
        // The first quarter returns when the slope has almost faded.
        var refusal = Assert.Throws<ArithmeticException>(() => Quarters(0.72).Fit(QuartersAfterGap));
        Assert.StartsWith("The value at row 25 says too little about the slope", refusal.Message, StringComparison.Ordinal);
        Assert.EndsWith(Remedies, refusal.Message, StringComparison.Ordinal);

        // This one says just enough, and the filter loses its precision later.
        var history = Simulated(41, 12);
        history.AsSpan(12, 5).Fill(double.NaN);
        var failure = Assert.Throws<ArithmeticException>(
            () => Forecasters.Structural(Trend.Damped, 12, 0.5, 1, 0.01, 0.04, 0.4).Fit(history));
        Assert.StartsWith("The filter failed at row 36 (LossOfPrecision). This can happen if", failure.Message,
            StringComparison.Ordinal);
        Assert.EndsWith(Remedies, failure.Message, StringComparison.Ordinal);
    }

    private const string Remedies = "Leave out the rows before the gap, if the others have a value for every part of the season "
        + "and one more. Otherwise use a trend that fades more slowly, or one that does not fade.";

    [Fact]
    public void ATrendThatDoesNotFadeIsRefusedOnlyAfterAVeryLongGap()
    {
        var method = Forecasters.Structural(Trend.Linear, 2, 0.5, 1);
        _ = method.Fit(AfterGap(501));
        var exception = Assert.Throws<ArithmeticException>(() => method.Fit(AfterGap(3001)));

        Assert.Contains("because the gap is too long after the first known value", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("fade", exception.Message, StringComparison.Ordinal);

        static double[] AfterGap(int gap) =>
            [.. Enumerable.Range(0, gap + 19).Select(i => i == 0 ? 10 : i >= gap && i % 2 == 1 ? i % 7 : double.NaN)];
    }

    // The reading sees the first entry alone, which is this share of the length of the column.
    [Theory]
    [InlineData(0.00099, 1, false)]
    [InlineData(0.00101, 1, true)]
    [InlineData(0.00099, 100, false)]
    [InlineData(0.00101, 100, true)]
    [InlineData(0.00099, 0.01, false)]
    [InlineData(0.00101, 0.01, true)]
    public void AReadingThatSaysTooLittleIsRefusedAtAThousandth(double share, double length, bool accepted)
    {
        var start = new UnknownStart([1, 0, 0, 1], [1, 0], [[length * share, length * Math.Sqrt(1 - share * share)]], fades: true);
        var state = FilterState.Create([0, 0], new ReadOnlyTensorSpan<double>([0, 0, 0, 0], [2, 2]));
        if (accepted)
        {
            Assert.True(start.Observe(state, 1, 0, 5).Succeeded);
            Assert.True(start.IsResolved);
        }
        else
        {
            Assert.Throws<ArithmeticException>(() => start.Observe(state, 1, 0, 5));
        }
    }

    private static Forecaster Quarters(double damping) =>
        Forecasters.Structural(Trend.Damped, 4, 0.25, 0.5, 0.01, 0.04, damping);

    // The first quarter comes back only in row 32, after each of the others has repeated.
    private static double[] QuartersAfterGap =>
    [
        10, .. Enumerable.Repeat(double.NaN, 20), 1, 3, 2, double.NaN, 5, 2, 4, double.NaN, 3, 6, 5, 7, 4, 8,
    ];

    [Fact]
    public void BothRemediesForAFadedSlopeWork()
    {
        // The first quarter comes back only near the end, after the others have repeated.
        var history = Simulated(60, 4);
        for (var row = 1; row < 56; row++)
        {
            history[row] = row >= 40 && row % 4 != 0 ? history[row] : double.NaN;
        }

        var faded = Forecasters.Structural(Trend.Damped, 4, 0.5, 1, damping: 0.7);
        Assert.Throws<ArithmeticException>(() => faded.Fit(history));
        _ = faded.Fit(history.AsSpan(41));
        _ = Forecasters.Structural(Trend.Linear, 4, 0.5, 1).Fit(history);
    }

    public static TheoryData<string, Trend, int, double> HistoriesWithGaps => new()
    {
        { "after the first reading", Trend.Damped, 12, 0.8 },
        { "after the first reading", Trend.Linear, 12, 1 },
        { "after the first reading", Trend.None, 12, 1 },
        { "after the first reading", Trend.Damped, 1, 0.3 },
        { "after a year", Trend.Damped, 12, 0.8 },
        { "after two years", Trend.Damped, 12, 0.3 },
        { "short", Trend.Damped, 12, 0.8 },
        { "scattered", Trend.Damped, 12, 0.5 },
    };

    [Theory]
    [MemberData(nameof(HistoriesWithGaps))]
    public void OrdinaryGapsAreAccepted(string gap, Trend trend, int season, double damping)
    {
        var history = Simulated(120, 12);
        for (var row = 0; row < history.Length; row++)
        {
            var missing = gap switch
            {
                "after the first reading" => row is > 0 and < 60,
                "after a year" => row is > 12 and < 60,
                "after two years" => row is >= 24 and < 84,
                "short" => row is > 0 and < 5,
                _ => row % 7 == 3,
            };
            history[row] = missing ? double.NaN : history[row];
        }

        var method = Forecasters.Structural(trend, season, 0.5, 1, damping: damping);
        Assert.True(double.IsFinite(method.Fit(history).Forecast(12).Total.GetInterval(0.9).Upper));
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
