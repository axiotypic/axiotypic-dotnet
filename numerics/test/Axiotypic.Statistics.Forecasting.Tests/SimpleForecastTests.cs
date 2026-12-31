// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.Forecasting;

public sealed class SimpleForecastTests
{
    private const double Missing = double.NaN;

    [Fact]
    public void FittingALongerHistoryNeedsNoMoreStorage()
    {
        var method = Forecasters.LastSeason(12);
        double[] history = [.. Enumerable.Range(0, 10_000).Select(i => (double)i)];
        var shortFit = AllocationCounter.Allocated(() => method.Fit(history.AsSpan(0, 24)));
        var longFit = AllocationCounter.Allocated(() => method.Fit(history));
        Assert.Equal(shortFit, longFit);
    }

    [Fact]
    public void ManySmallStepsStillContributeAfterALargeStep()
    {
        // After one step of size 1, each squared step is 2^-54. Adding them one at a time to 1 loses them all.
        const int smallSteps = 131_072;
        var history = new double[smallSteps + 2];
        history[0] = 1;
        for (var i = 2; i < history.Length; i += 2)
        {
            history[i] = Math.ScaleB(1, -27);
        }

        var variance = (1 + Math.ScaleB(smallSteps, -54)) / (smallSteps + 1);
        var expected = ForecastValue.FromStudentT(0, Math.Sqrt(variance), smallSteps + 1).GetInterval(0.9);
        var actual = Forecasters.LastValue().Fit(history).Forecast(1).Total.GetInterval(0.9);

        Assert.Equal(expected.Upper, actual.Upper, 1e-12 * expected.Upper);
        Assert.Equal(-actual.Upper, actual.Lower);
    }

    [Fact]
    public void ABacktestMatchesFreshFitsAcrossGapsAndChangesOfScale()
    {
        double[] values =
        [
            0, 1, 4, 7, 8, 9, Missing, Missing, Missing, Missing, 4, 1e100, -1e100, 0, 1, Missing, 2, 3, 1, 4, 6,
        ];
        const int horizon = 5;
        const int origins = 11;
        const double level = 0.8;
        var report = Backtest.Run(Forecasters.LastSeason(2), Series.Create(values), horizon, origins, season: 4, level);

        Compare(Forecasters.LastSeason(2), report.Method);
        Compare(Forecasters.LastValue(), report.LastValue);
        Compare(Forecasters.LastSeason(4), report.LastSeason);

        void Compare(Forecaster method, BacktestResult result)
        {
            for (var origin = 0; origin < origins; origin++)
            {
                var length = values.Length - horizon - origins + 1 + origin;
                var expected = method.Fit(values.AsSpan(0, length)).Forecast(horizon);
                Check(expected.Total, result.Total.Predictions[origin]);
                for (var i = 0; i < horizon; i++)
                {
                    Check(expected.Periods[i], result.Periods[i].Predictions[origin]);
                }
            }
        }

        static void Check(ForecastValue expected, BacktestPrediction actual)
        {
            Assert.Equal(expected.Point, actual.Point);
            Assert.Equal(expected.GetInterval(level), (actual.Lower, actual.Upper));
        }
    }

    [Fact]
    public void LastValueMatchesAHandCalculation()
    {
        // The changes are 2, -1 and 4, so the variance of a step is (4 + 1 + 16) / 3 = 7, with 3 degrees of freedom.
        // The variance is 7 one ahead, 14 two ahead and 21 three ahead. The errors of the total of three are three times
        // the first step, twice the second and once the third: (9 + 4 + 1) * 7 = 98.
        // A printed table gives 2.3534 for the 95% point of Student's t with 3 degrees of freedom.
        var forecast = Forecasters.LastValue().Fit([10, 12, 11, 15]).Forecast(3);

        Assert.Equal([15.0, 15.0, 15.0], forecast.Periods.Select(p => p.Point));
        Assert.Equal(45.0, forecast.Total.Point);
        AssertInterval(15, 2.3534 * Math.Sqrt(7), forecast.Periods[0]);
        AssertInterval(15, 2.3534 * Math.Sqrt(14), forecast.Periods[1]);
        AssertInterval(15, 2.3534 * Math.Sqrt(21), forecast.Periods[2]);
        AssertInterval(45, 2.3534 * Math.Sqrt(98), forecast.Total);
    }

    [Fact]
    public void ASeasonalTotalCanCancelEvenWhenTheRepeatedValuesWouldOverflow()
    {
        var large = double.MaxValue;
        var model = Forecasters.LastSeason(3).Fit([1, -large, large, 1, -large, large]);

        // The large values cancel in each full season. A seventh period adds one more unit.
        Assert.Equal(2, model.Forecast(6).Total.Point);
        Assert.Equal(3, model.Forecast(7).Total.Point);
    }

    [Fact]
    public void LastSeasonMatchesAHandCalculation()
    {
        // With a season of 2, the changes are 11 - 10 = 1 and 15 - 12 = 3. The variance of a step is (1 + 9) / 2 = 5,
        // with 2 degrees of freedom. The third period is two seasons after its last value, so its variance is 10.
        // The total has 11 twice, with variance (4 + 1) * 5 = 25, and 15 once, with variance 5: 30 together.
        // The 95% point of Student's t with 2 degrees of freedom is 0.9 / sqrt(2 * 0.95 * 0.05) = 2.9200.
        var forecast = Forecasters.LastSeason(2).Fit([10, 12, 11, 15]).Forecast(3);

        Assert.Equal([11.0, 15.0, 11.0], forecast.Periods.Select(p => p.Point));
        Assert.Equal(37.0, forecast.Total.Point);
        AssertInterval(11, 2.92 * Math.Sqrt(5), forecast.Periods[0]);
        AssertInterval(15, 2.92 * Math.Sqrt(5), forecast.Periods[1]);
        AssertInterval(11, 2.92 * Math.Sqrt(10), forecast.Periods[2]);
        AssertInterval(37, 2.92 * Math.Sqrt(30), forecast.Total);
    }

    [Fact]
    public void AMissingValueWidensTheRange()
    {
        // The changes are 2 over one period and 6 over two, so the variance of a step is (4 + 36 / 2) / 2 = 11.
        // The last value is one period before the end. The next period is therefore two steps away, and the one after
        // it three. The total has both missing steps twice: the first two steps twice and the third once,
        // (4 + 4 + 1) * 11 = 99.
        var forecast = Forecasters.LastValue().Fit([10, 12, Missing, 18, Missing]).Forecast(2);

        Assert.Equal([18.0, 18.0], forecast.Periods.Select(p => p.Point));
        AssertInterval(18, 2.92 * Math.Sqrt(22), forecast.Periods[0]);
        AssertInterval(18, 2.92 * Math.Sqrt(33), forecast.Periods[1]);
        AssertInterval(36, 2.92 * Math.Sqrt(99), forecast.Total);
    }

    [Fact]
    public void AMissingMonthTakesTheValueOfTheYearBefore()
    {
        double[] history = [.. Enumerable.Range(0, 36).Select(i => 100.0 + i)];
        history[26] = Missing;

        var forecast = Forecasters.LastSeason(12).Fit(history).Forecast(12);

        Assert.Equal(125.0, forecast.Periods[1].Point);
        Assert.Equal(114.0, forecast.Periods[2].Point);
        Assert.Equal(127.0, forecast.Periods[3].Point);
        Assert.Equal(Width(forecast.Periods[1]) * Math.Sqrt(2), Width(forecast.Periods[2]), 1e-9);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(52)]
    public void ASeasonCanHaveAnyLength(int season)
    {
        double[] history = [.. Enumerable.Range(0, (2 * season) + 3).Select(i => (double)(i * i % 17))];

        var forecast = Forecasters.LastSeason(season).Fit(history).Forecast(season + 2);

        Assert.All(Enumerable.Range(0, season + 2), i =>
            Assert.Equal(history[history.Length - season + (i % season)], forecast.Periods[i].Point));
    }

    [Fact]
    public void ASeasonOfOnePeriodIsTheLastValue()
    {
        double[] history = [3, 5, Missing, 4, 9];
        var season = Forecasters.LastSeason(1).Fit(history).Forecast(4);
        var value = Forecasters.LastValue().Fit(history).Forecast(4);

        Assert.Equal(value.Periods.Select(p => p.GetInterval(0.8)), season.Periods.Select(p => p.GetInterval(0.8)));
        Assert.Equal(value.Total.GetInterval(0.8), season.Total.GetInterval(0.8));
    }

    [Fact]
    public void AConstantSeriesHasARangeOfNoWidth()
    {
        var forecast = Forecasters.LastSeason(4).Fit([.. Enumerable.Repeat(7.0, 12)]).Forecast(6);

        Assert.All(forecast.Periods, p => Assert.Equal((7.0, 7.0), p.GetInterval(0.99)));
        Assert.Equal((42.0, 42.0), forecast.Total.GetInterval(0.99));
    }

    [Fact]
    public void ChangesOfOneSizeAreAlwaysInsideTheRange()
    {
        // The README gives this example of changes that are not normal. Each change is up or down by one, so the
        // estimate of a step is one, and the t value for 90% is never less than the normal 1.645.
        var (lower, upper) = Forecasters.LastValue().Fit([0, 1, 0, -1, 0, 1, 2, 1]).Forecast(1).Total.GetInterval(0.9);

        Assert.True(lower < 0 && 2 < upper);
    }

    [Fact]
    public void ATotalCanBeZero()
    {
        var total = Forecasters.LastSeason(2).Fit([4, -6, 5, -5]).Forecast(2).Total;

        Assert.Equal(0.0, total.Point);
        AssertInterval(0, 2.92 * Math.Sqrt(2), total);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(-1040)]
    public void HugeAndTinyValuesGiveTheSameForecastOnAnotherScale(int exponent)
    {
        // At 2^-1040 the values are subnormal. They still have enough bits, because each is a multiple of 1/4.
        double[] history = [10, 12.25, 11, 15.5, 14, 9.75, 13];
        double[] scaled = [.. history.Select(v => Math.ScaleB(v, exponent))];

        foreach (var method in (Forecaster[])[Forecasters.LastValue(), Forecasters.LastSeason(3)])
        {
            var expected = method.Fit(history).Forecast(5).Total;
            var actual = method.Fit(scaled).Forecast(5).Total;

            Assert.Equal(Math.ScaleB(expected.Point, exponent), actual.Point);
            // A subnormal result has fewer digits, here at least 30 bits.
            Assert.Equal(1.0, Math.ScaleB(Width(actual), -exponent) / Width(expected), 1e-8);
        }
    }

    [Fact]
    public void AForecastTooLargeForADoubleIsRefused()
    {
        var model = Forecasters.LastValue().Fit([1e308, 1e308]);

        Assert.Equal(1e308, model.Forecast(1).Total.Point);
        Assert.Throws<OverflowException>(() => model.Forecast(2));
    }

    [Fact]
    public void ARangeTooLargeForADoubleHasInfiniteEnds()
    {
        Assert.Equal(
            (double.NegativeInfinity, double.PositiveInfinity),
            Forecasters.LastValue().Fit([-1.5e308, 1.5e308]).Forecast(1).Total.GetInterval(0.9));
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AnInfiniteValueIsRefused(double value)
    {
        var fromSpan = Assert.Throws<ArgumentException>(() => Forecasters.LastValue().Fit([1, 2, value]));
        var fromSeries = Assert.Throws<ArgumentException>(
            () => Forecasters.LastValue().Fit(Series.Create([1, 2, value])));

        Assert.Contains("row 2", fromSpan.Message, StringComparison.Ordinal);
        Assert.Equal(fromSpan.Message, fromSeries.Message);
        Assert.Equal("history", fromSpan.ParamName);
    }

    [Fact]
    public void AShortHistoryIsRefusedWithTheLengthItNeeds()
    {
        Assert.Throws<ArgumentException>(() => Forecasters.LastValue().Fit([]));
        Assert.Throws<ArgumentException>(() => Forecasters.LastValue().Fit([5, Missing, Missing]));
        var error = Assert.Throws<ArgumentException>(() => Forecasters.LastSeason(12).Fit(new double[12]));

        Assert.Contains("13 periods", error.Message, StringComparison.Ordinal);
        Assert.Equal(12, Forecasters.LastSeason(12).Fit(new double[13]).Forecast(12).Horizon);
    }

    [Fact]
    public void APartOfTheSeasonWithNoKnownValueIsRefused()
    {
        var error = Assert.Throws<ArgumentException>(
            () => Forecasters.LastSeason(3).Fit([1, Missing, 3, 2, Missing, 4]));

        Assert.Contains("Part 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MoneyInDecimalGivesTheSameForecastAsDouble()
    {
        var money = Forecasters.LastSeason(2).Fit(Series.Create([10.25m, 12.5m, 11m, 15.75m, 9m])).Forecast(3).Total;
        var number = Forecasters.LastSeason(2).Fit([10.25, 12.5, 11, 15.75, 9]).Forecast(3).Total;

        Assert.Equal(number.Point, money.Point);
        Assert.Equal(number.GetInterval(0.9), money.GetInterval(0.9));
    }

    [Fact]
    public void EachKindOfMissingValueIsRead()
    {
        // The hand calculation is in AMissingValueWidensTheRange.
        Check<NaInt<int>>([10, 12, NaInt<int>.Na, 18, NaInt<int>.Na]);
        Check<NaInt<long>>([10, 12, NaInt<long>.Na, 18, NaInt<long>.Na]);
        Check<NaFloat<double>>([10, 12, NaFloat<double>.Na, 18, NaFloat<double>.Na]);
        Check<float>([10, 12, float.NaN, 18, float.NaN]);

        static void Check<T>(T[] values)
            where T : struct, INumberBase<T> =>
            AssertInterval(
                36, 2.92 * Math.Sqrt(99), Forecasters.LastValue().Fit(Series.Create(values)).Forecast(2).Total);
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        Assert.Throws<ArgumentOutOfRangeException>("season", () => Forecasters.LastSeason(0));
        Assert.Throws<ArgumentNullException>("history", () => Forecasters.LastValue().Fit<double>(null!));
        Assert.Throws<ArgumentOutOfRangeException>("horizon", () => Forecasters.LastValue().Fit([1, 2]).Forecast(0));
    }

    /// <summary>Allows for a t value that is printed to four decimals.</summary>
    private static void AssertInterval(double point, double reach, ForecastValue value)
    {
        var (lower, upper) = value.GetInterval(0.9);

        Assert.Equal(point - reach, lower, 1e-4 * reach);
        Assert.Equal(point + reach, upper, 1e-4 * reach);
    }

    private static double Width(ForecastValue value)
    {
        var (lower, upper) = value.GetInterval(0.9);

        return upper - lower;
    }
}
