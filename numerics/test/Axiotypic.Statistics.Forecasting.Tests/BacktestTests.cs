// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Forecasting;

public sealed class BacktestTests
{
    private const double Missing = double.NaN;

    public static TheoryData<string> Methods => ["Last value", "Last season", "Straight line"];

    [Theory]
    [MemberData(nameof(Methods))]
    public void ChangingALaterValueCannotChangeAnEarlierForecast(string name)
    {
        const int horizon = 3;
        const int origins = 8;
        double[] values = [.. RandomNumbers.Accumulate(RandomNumbers.Normal(new Philox(234), 24)).Select(v => 50 + v)];
        var before = Backtest.Run(Create(name), Series.Create((double[])[.. values]), horizon, origins, season: 4);

        for (var origin = 0; origin < origins; origin++)
        {
            var length = before.Method.Total.Predictions[origin].HistoryLength;

            // Change one later value, then all of them, by a little and by a lot.
            for (var row = length; row <= values.Length; row++)
            {
                foreach (var change in (double[])[1e-9, 1e12])
                {
                    var changed = values.Select((v, i) => i == row || (row == values.Length && i >= length) ? v + change : v);
                    var after = Backtest.Run(Create(name), Series.Create(changed.ToArray()), horizon, origins, season: 4);

                    AssertSameUpTo(origin, before.Method, after.Method);
                    AssertSameUpTo(origin, before.LastValue, after.LastValue);
                    AssertSameUpTo(origin, before.LastSeason, after.LastSeason);
                }
            }
        }

        static void AssertSameUpTo(int origin, BacktestResult before, BacktestResult after)
        {
            foreach (var (b, a) in before.Periods.Append(before.Total).Zip(after.Periods.Append(after.Total)))
            {
                for (var i = 0; i <= origin; i++)
                {
                    Assert.Equal(Bits(b.Predictions[i]), Bits(a.Predictions[i]));
                }
            }
        }

        static long[] Bits(BacktestPrediction p) =>
            [.. new[] { p.Point, p.Lower, p.Upper, p.PastChange }.Select(BitConverter.DoubleToInt64Bits)];
    }

    [Fact]
    public void AMethodReceivesTheEarlierValuesAndNoOthers()
    {
        double[] values = [1, 2, 4, 3, 5, 7, 6, 9];
        List<double[]> histories = [];
        var method = new FunctionForecaster("Recorder", (history, horizon) =>
        {
            histories.Add(history);
            return FunctionForecaster.Points(new double[horizon]);
        });

        Backtest.Run(method, Series.Create(values), horizon: 2, origins: 3, season: 1);

        Assert.Equal([values[..4], values[..5], values[..6]], histories);
    }

    [Fact]
    public void AMethodThatIsBetterBeatsTheSimpleForecasts()
    {
        double[] values = [.. Enumerable.Range(0, 40).Select(i => 3.0 * i)];

        var report = Backtest.Run(FunctionForecaster.StraightLine, Series.Create(values), 6, 10, season: 12);

        Assert.True(report.BeatsSimpleForecasts);
        Assert.True(report.BeatsSimpleForecastsOnTotal);
        Assert.Contains(
            "For the total, Straight line had a smaller error than both simple forecasts in this test.",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void ATieDoesNotBeatTheSimpleForecasts()
    {
        // The season is strong, so last season beats last value. The method is last season again.
        double[] values = [1, 5, 9, 1, 5, 8, 1, 6, 9, 1, 5, 9];

        var report = Backtest.Run(Forecasters.LastSeason(3), Series.Create(values), 2, 3, season: 3);

        Assert.True(report.Method.Overall.MeanAbsoluteError < report.LastValue.Overall.MeanAbsoluteError);
        Assert.False(report.BeatsSimpleForecasts);
        Assert.Contains(
            "For single periods, Last season (3) had the same error as Last season (3).",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AMethodCanBeatTheSimpleForecastsOnMonthsAndNotOnTheTotal()
    {
        double[] values = [.. Enumerable.Range(0, 20).Select(i => 3.0 * i)];
        var method = new FunctionForecaster("Bad total", (history, horizon) => new Forecast(
            Enumerable.Range(history.Length, horizon).Select(i => ForecastValue.FromPoint(3.0 * i)),
            ForecastValue.FromPoint(1000)));

        var report = Backtest.Run(method, Series.Create(values), 2, 3, season: 4);

        Assert.True(report.BeatsSimpleForecasts);
        Assert.False(report.BeatsSimpleForecastsOnTotal);
        Assert.Contains(
            "For the total, Bad total did not beat Last value or Last season (4).",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void BeatingOneSimpleForecastIsNotEnough()
    {
        // The series climbs, so last season is further off than last value, and this method lies between them.
        double[] values = [.. Enumerable.Range(0, 20).Select(i => (double)i)];
        var method = new FunctionForecaster(
            "Value before last", (history, horizon) => FunctionForecaster.Points(Enumerable.Repeat(history[^2], horizon)));

        var report = Backtest.Run(method, Series.Create(values), 2, 3, season: 4);

        Assert.False(report.BeatsSimpleForecasts);
        Assert.Contains(
            "For single periods, Value before last did not beat Last value.",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingOutcomeIsNotScored()
    {
        double[] values = [1, 2, 4, 3, 5, 7, Missing, 9];

        var report = Backtest.Run(Forecasters.LastValue(), Series.Create(values), horizon: 2, origins: 3, season: 1);

        // The starting points come after rows 3, 4 and 5. Row 6 is two ahead of the second and one ahead of the third.
        Assert.Equal([2, 2], report.LastValue.Periods.Select(p => p.Count));
        Assert.Equal(1, report.LastValue.Total.Count);
        // Errors one ahead are 5 - 3 and 7 - 5. Two ahead, they are 7 - 3 and 9 - 7.
        Assert.Equal(2.0, report.LastValue.Periods[0].MeanAbsoluteError);
        Assert.Equal(3.0, report.LastValue.Periods[1].MeanAbsoluteError);
        // The only complete total is 5 + 7, against 3 + 3.
        Assert.Equal(6.0, report.LastValue.Total.MeanAbsoluteError);
        Assert.Null(report.LastValue.Periods[1].Predictions[1].IsHeld);
        // The variance of a step is 6 / 3 = 2 at the first starting point and 10 / 4 = 2.5 at the second, so the ranges
        // one ahead reach 3.33 and 3.37. Both hold an error of 2, and the missing outcome does not count as a miss.
        Assert.Equal(1.0, report.LastValue.Periods[0].Coverage);
        Assert.Contains(
            "Not scored, because an outcome is missing: 2 of 6 single periods and 2 of 3 totals.",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void ATestWithNoKnownTotalSaysSo()
    {
        double[] values = [1, 2, 4, 3, 5, Missing, 7];

        var report = Backtest.Run(Forecasters.LastValue(), Series.Create(values), horizon: 3, origins: 1, season: 1);

        Assert.Equal(double.NaN, report.Method.Total.MeanAbsoluteError);
        Assert.Equal(double.NaN, report.Method.Total.Coverage);
        Assert.False(report.BeatsSimpleForecastsOnTotal);
        Assert.Contains(
            "For the total, no outcome is known",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AMissingValueIsLeftOutOfThePastChange()
    {
        // The neighbors that are both known are 1 and 3, then 10 and 14. The change from 3 to 10 takes two periods.
        double[] values = [1, 3, Missing, 10, 14, 20];

        var report = Backtest.Run(Forecasters.LastValue(), Series.Create(values), horizon: 1, origins: 4, season: 1);

        Assert.Equal([2.0, 2, 2, 3], report.Method.Total.Predictions.Select(p => p.PastChange));
    }

    [Fact]
    public void AConstantSeriesHasNoScaledError()
    {
        var report = Backtest.Run(
            Forecasters.LastValue(), Series.Create(Enumerable.Repeat(5.0, 12).ToArray()), 2, 3, season: 4);

        Assert.Equal(0.0, report.Method.Overall.MeanAbsoluteError);
        Assert.Equal(1.0, report.Method.Overall.Coverage);
        Assert.Equal(double.NaN, report.Method.Overall.MeanAbsoluteScaledError);
        Assert.Equal(0, report.Method.Overall.ScaledCount);
        Assert.Contains(
            "leaves out 6 of 6 forecasts",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ATotalThatRepeatsExactlyHasNoError(int season)
    {
        // Twelve times 0.1 and 0.1 added twelve times differ in the last bit, which a range of no width does not forgive.
        double[] values = [.. Enumerable.Range(0, 48).Select(i => 0.1 + (i % season))];

        var report = Backtest.Run(Forecasters.LastSeason(season), Series.Create(values), 12, 24, season);

        Assert.Equal(0.0, report.Method.Total.MeanAbsoluteError);
        Assert.Equal(1.0, report.Method.Total.Coverage);
    }

    [Fact]
    public void ATotalThatFitsIsFiniteEvenIfPartOfItsSumIsNot()
    {
        double[] values = [0, 1, 1.5e308, 1.5e308, -1.5e308];
        var method = new FunctionForecaster(
            "Zero", (_, horizon) => new Forecast(
                Enumerable.Repeat(ForecastValue.FromPoint(0), horizon), ForecastValue.FromPoint(0)));

        var report = Backtest.Run(method, Series.Create(values), 3, 1, season: 1);

        Assert.Equal(1.5e308, report.Method.Total.MeanAbsoluteError, 1e293);
    }

    [Fact]
    public void APastChangeTooLargeForADoubleIsLeftOutOfTheScaledError()
    {
        // The only change between neighbors is 2.4e308. Dividing by infinity would give a scaled error of zero, which
        // looks perfect. The values after gaps add steps of zero, so that the ranges still fit.
        const double large = 1.2e308;
        double[] values = [-large, large, Missing, large, Missing, large, Missing, large, 0];

        var report = Backtest.Run(Forecasters.LastValue(), Series.Create(values), 1, 1, season: 1);

        Assert.Equal(large, report.Method.Overall.MeanAbsoluteError);
        Assert.Equal(double.NaN, report.Method.Overall.MeanAbsoluteScaledError);
        Assert.Equal(0, report.Method.Overall.ScaledCount);
    }

    [Fact]
    public void ASmallOutcomeSurvivesInATotalWhereLargeOnesCancel()
    {
        double[] values = [.. Enumerable.Repeat<double[]>([1e16, 1, -1e16], 3).SelectMany(v => v)];

        var report = Backtest.Run(Forecasters.LastSeason(3), Series.Create(values), 3, 1, season: 3);

        Assert.Equal(1.0, report.Method.Total.Predictions[0].Outcome);
        Assert.Equal(1.0, report.Method.Total.Predictions[0].Point);
        Assert.Equal(1.0, report.Method.Total.Coverage);
    }

    [Fact]
    public void ASmallChangeBesideALargeValueCounts()
    {
        // The neighbors that are both known are 1e300 twice, which adds a change of zero, and then 0 and 1e-20.
        double[] values = [1e300, 1e300, Missing, 0, 1e-20, 3e-20];

        var report = Backtest.Run(Forecasters.LastValue(), Series.Create(values), 1, 1, season: 1);

        Assert.Equal(5e-21, report.LastValue.Total.Predictions[0].PastChange);
    }

    [Fact]
    public void AnErrorTooLargeForADoubleCanStillBeScaled()
    {
        // The changes are 1e308 and 0, so the past change is 5e307. The error is -2e308, which is 4 times that.
        double[] values = [0, 1e308, 1e308, -1e308];

        var report = Backtest.Run(Forecasters.LastValue(), Series.Create(values), 1, 1, season: 1);

        Assert.Equal(double.PositiveInfinity, report.Method.Overall.MeanAbsoluteError);
        Assert.Equal(4.0, report.Method.Overall.MeanAbsoluteScaledError, 1e-15);
    }

    [Fact]
    public void AScaledErrorCanOverflowWhileItsMeanFits()
    {
        // The two errors divided by the past change of 0.5 are twice the largest double and zero.
        var report = Backtest.Run(
            Forecasters.LastValue(), Series.Create([0.5, 0, double.MaxValue, 0]), 2, 1, season: 1);

        Assert.Equal(double.PositiveInfinity, report.Method.Periods[0].MeanAbsoluteScaledError);
        Assert.Equal(double.MaxValue, report.Method.Overall.MeanAbsoluteScaledError);
    }

    [Fact]
    public void AScaledErrorBelowTheSmallestDoubleStillContributesToItsMean()
    {
        // In units of the smallest double, the scaled errors are 0.5 and 1. Their mean of 0.75 rounds to 1.
        var report = Backtest.Run(
            Forecasters.LastValue(), Series.Create([2, 0, double.Epsilon, 2 * double.Epsilon]), 2, 1, season: 1);

        Assert.Equal(0.0, report.Method.Periods[0].MeanAbsoluteScaledError);
        Assert.Equal(double.Epsilon, report.Method.Overall.MeanAbsoluteScaledError);
    }

    [Fact]
    public void OverallUsesThePredictionsInPeriodOrderAndCountsEachKnownOutcome()
    {
        // With two histories ending in zero, each forecast is zero. The past changes are 1 and 0.5.
        // The second error one period ahead is 1e308, so its scaled error overflows.
        var report = Backtest.Run(
            Forecasters.LastValue(), Series.Create([1, 0, 0, 1e308, Missing, 0]), horizon: 3, origins: 2, season: 1);

        var overall = report.Method.Overall;
        Assert.Equal([0, 1e308, 1e308, Missing, Missing, 0], overall.Predictions.Select(p => p.Outcome));
        Assert.Equal(report.Method.Periods.SelectMany(p => p.Predictions), overall.Predictions);
        Assert.Equal((4, 4, 4), (overall.Count, overall.ScaledCount, overall.CoverageCount));
        Assert.Equal(5e307, overall.MeanAbsoluteError);
        Assert.Equal(7.5e307, overall.MeanAbsoluteScaledError);
        Assert.Equal(0.5, overall.Coverage);
    }

    [Fact]
    public void AReportCannotBeChangedThroughItsLists()
    {
        var report = Backtest.Run(Forecasters.LastValue(), Series.Create([1.0, 2, 4, 5.5]), 2, 1, season: 1);

        Check(report.Method.Periods);
        Check(report.Method.Overall.Predictions);
        Check(report.Method.Total.Predictions);
        Assert.All(report.Method.Periods, period => Check(period.Predictions));

        static void Check<T>(IReadOnlyList<T> list)
        {
            // A read-only wrapper can still give out the array that it wraps, as its SyncRoot.
            if (list is IList<T> items)
            {
                Assert.Throws<NotSupportedException>(() => items[0] = default!);
            }

            if (list is System.Collections.ICollection collection)
            {
                Assert.Throws<NotSupportedException>(() => collection.SyncRoot);
            }
        }
    }

    [Fact]
    public void ErrorsThatAddUpToTheSameAreATie()
    {
        // The method misses by 0 and 1.1 - 0.1. Last value misses by 0.2 - 0.1 and 1.1 - 0.2. Both add up to 1.1 - 0.1,
        // even for the stored values. Rounding each difference first makes last value look worse.
        double[] values = [0, 0, 0.2, 0.1, 0.2, 1.1];

        var report = Backtest.Run(Forecasters.LastSeason(2), Series.Create(values), 1, 2, season: 3);

        Assert.Equal(report.LastValue.Overall.MeanAbsoluteError, report.Method.Overall.MeanAbsoluteError);
        Assert.False(report.BeatsSimpleForecasts);
        Assert.False(report.BeatsSimpleForecastsOnTotal);
        Assert.Contains(
            "For single periods, Last season (2) had the same error as Last value.",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AMeanThatFitsIsFiniteEvenIfAnErrorIsNot()
    {
        // Last value misses by 2e308 and 3e307, with a mean of 1.15e308. The method misses by 1e308 and 1.7e308.
        double[] values = [0, 0, 1e308, -1e308, -7e307];

        var report = Backtest.Run(Forecasters.LastSeason(2), Series.Create(values), 1, 2, season: 1);

        Assert.Equal(1.15e308, report.LastValue.Overall.MeanAbsoluteError, 1e293);
        Assert.Equal(1.35e308, report.Method.Overall.MeanAbsoluteError, 1e293);
        Assert.False(report.BeatsSimpleForecasts);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ATotalAndAnEndThatBothOverflowAreNotCompared(int sign)
    {
        // The same series on an ordinary scale, 0, 1.3, 17 and 17, misses: the total is 34 and the range ends at 20.95.
        double[] values = [0, sign * 1.3e307, sign * 1.7e308, sign * 1.7e308];

        var report = Backtest.Run(Forecasters.LastValue(), Series.Create(values), 2, 1, season: 1);

        Assert.Null(report.Method.Total.Predictions[0].IsHeld);
        Assert.Equal(double.PositiveInfinity, report.Method.Total.MeanAbsoluteScaledError);
        Assert.Equal(0, report.Method.Total.CoverageCount);
        Assert.Equal(double.NaN, report.Method.Total.Coverage);
        Assert.Contains(
            "For the total, Last value had an error too large to compare with Last value or Last season (1).",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheReportCountsComparableTotalsForEachSimpleForecast()
    {
        // The first total and the upper ends of both simple ranges overflow. The second total fits.
        var method = new FunctionForecaster("Zero", (_, horizon) => new Forecast(
            Enumerable.Repeat(ForecastValue.FromPoint(0), horizon), ForecastValue.FromStudentT(0, 1, 5)));
        var report = Backtest.Run(method, Series.Create([1e308, 0, 6e307, 1.3e308, 0]), 2, 2, season: 1);

        Assert.Equal(2, report.Method.Total.CoverageCount);
        Assert.Equal(1, report.LastValue.Total.CoverageCount);
        Assert.Equal(1, report.LastSeason.Total.CoverageCount);
        var text = report.ToString(CultureInfo.InvariantCulture);
        Assert.Contains("The share held for Last value uses 1 of 2 totals", text, StringComparison.Ordinal);
        Assert.Contains("The share held for Last season (1) uses 1 of 2 totals", text, StringComparison.Ordinal);
        Assert.DoesNotContain("The share held for Zero", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnInfiniteOutcomeOutsideAFiniteRangeIsAMiss()
    {
        var method = new FunctionForecaster("Zero", (_, horizon) => new Forecast(
            Enumerable.Repeat(ForecastValue.FromPoint(0), horizon), ForecastValue.FromStudentT(0, 1, 5)));

        var report = Backtest.Run(method, Series.Create([0, 1.3e307, 1.7e308, 1.7e308]), 2, 1, season: 1);

        Assert.False(report.Method.Total.Predictions[0].IsHeld);
    }

    [Fact]
    public void AHistoryWithNoKnownNeighborsHasNoScaledError()
    {
        var report = Backtest.Run(Forecasters.LastValue(), Series.Create([1, Missing, 3, 8]), 1, 1, season: 1);

        Assert.Equal(0, report.Method.Overall.ScaledCount);
        Assert.Contains(
            "leaves out 1 of 1 forecasts, because the mean change in their history is zero or could not be calculated.",
            report.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheReportCountsTheRangesBehindTheCoverage()
    {
        // Only the first of the two periods has a range.
        var method = new FunctionForecaster("Mixed", (_, _) => new Forecast(
            [ForecastValue.FromStudentT(5, 1, 5), ForecastValue.FromPoint(5)], ForecastValue.FromPoint(10)));

        var report = Backtest.Run(method, Series.Create([1.0, 2, 4, 5, 9]), 2, 1, season: 1);

        Assert.Equal((2, 1, 1.0), (report.Method.Overall.Count, report.Method.Overall.CoverageCount, report.Method.Overall.Coverage));
        var text = report.ToString(CultureInfo.InvariantCulture);
        Assert.Contains(
            "The share held for Mixed uses 1 of 2 single periods, because the others have no range or are too large to "
                + "compare.",
            text,
            StringComparison.Ordinal);
        Assert.DoesNotContain("of 1 total", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TooFewKnownValuesBeforeTheFirstStartingPointAreRefused()
    {
        var error = Assert.Throws<ArgumentException>(
            "series", () => Backtest.Run(Forecasters.LastValue(), Series.Create([1, Missing, 3, 4, Missing, 6, 7]), 1, 1, 3));

        Assert.Contains("after 6 periods", error.Message, StringComparison.Ordinal);
        Assert.Contains("Last season (3)", error.Message, StringComparison.Ordinal);
        Assert.NotNull(error.InnerException);
    }

    [Fact]
    public void ALastSeasonOfAnotherLengthHasItsOwnName()
    {
        double[] values = [.. Enumerable.Range(0, 30).Select(i => (double)(i * i % 11))];

        var report = Backtest.Run(Forecasters.LastSeason(4), Series.Create(values), 2, 3, season: 12);

        Assert.Equal("Last season (4)", report.Method.Name);
        Assert.Equal("Last season (12)", report.LastSeason.Name);
    }

    [Fact]
    public void AStartingPointWithNoPastChangeIsLeftOutOfTheScaledError()
    {
        // At the first starting point every value is 5. At the second, the changes are 0, 0, 0 and 4.
        var report = Backtest.Run(Forecasters.LastValue(), Series.Create([5.0, 5, 5, 5, 9, 12]), 1, 2, season: 1);

        Assert.Equal((2, 1), (report.Method.Overall.Count, report.Method.Overall.ScaledCount));
        Assert.Equal(3.5, report.Method.Overall.MeanAbsoluteError);
        Assert.Equal(3.0, report.Method.Overall.MeanAbsoluteScaledError);
    }

    [Fact]
    public void ATotalOfZeroIsScored()
    {
        double[] values = [4, -4, 4, -4, 5, -5, 5, -5];

        var report = Backtest.Run(Forecasters.LastSeason(2), Series.Create(values), horizon: 2, origins: 1, season: 2);

        Assert.Equal(0.0, report.Method.Total.Predictions[0].Outcome);
        Assert.Equal(0.0, report.Method.Total.MeanAbsoluteError);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(-1000)]
    public void HugeAndTinyValuesGiveTheSameReportOnAnotherScale(int exponent)
    {
        double[] values = [10, 12, 11, 15, 12, 16, 8, 30, 21, 17];
        var expected = Backtest.Run(FunctionForecaster.StraightLine, Series.Create(values), 2, 3, season: 4);

        var actual = Backtest.Run(
            FunctionForecaster.StraightLine,
            Series.Create(values.Select(v => Math.ScaleB(v, exponent)).ToArray()), 2, 3, season: 4);

        foreach (var (e, a) in new[] { expected.Method, expected.LastValue, expected.LastSeason }
            .Zip([actual.Method, actual.LastValue, actual.LastSeason]))
        {
            Assert.Equal(e.Overall.MeanAbsoluteError, Math.ScaleB(a.Overall.MeanAbsoluteError, -exponent), 1e-12);
            Assert.Equal(e.Overall.MeanAbsoluteScaledError, a.Overall.MeanAbsoluteScaledError, 1e-12);
            Assert.Equal(e.Overall.Coverage, a.Overall.Coverage);
        }
    }

    [Fact]
    public void AnErrorTooLargeForADoubleIsInfinite()
    {
        double[] values = [1e308, 1e308, 1e308, -1e308];

        var report = Backtest.Run(Forecasters.LastValue(), Series.Create(values), 1, 1, season: 1);

        Assert.Equal(double.PositiveInfinity, report.Method.Overall.MeanAbsoluteError);
        Assert.Equal(0.0, report.Method.Overall.Coverage);
    }

    [Fact]
    public void MoneyInDecimalGivesTheSameReportAsDouble()
    {
        double[] values = [10.25, 12.5, 11, 15.75, 12, 16.5, 8, 30];
        var money = Series.Create(values.Select(v => (decimal)v).ToArray());

        Assert.Equal(
            Backtest.Run(Forecasters.LastValue(), Series.Create(values), 2, 3, season: 2).ToString(CultureInfo.InvariantCulture),
            Backtest.Run(Forecasters.LastValue(), money, 2, 3, season: 2).ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ASeriesShorterThanTheTestIsRefusedWithTheLengthItNeeds()
    {
        // 12 for the season, 12 ahead and 3 starting points: 27 periods.
        double[] values = [.. Enumerable.Range(0, 27).Select(i => (double)(i % 5))];

        var error = Assert.Throws<ArgumentException>("series", () => Run(values[..26]));

        Assert.Contains("26 periods, and this test needs 27", error.Message, StringComparison.Ordinal);
        Assert.Equal(13, Run(values).Method.Total.Predictions[0].HistoryLength);

        static BacktestReport Run(double[] values) =>
            Backtest.Run(Forecasters.LastSeason(12), Series.Create(values), 12, 3, season: 12);
    }

    [Fact]
    public void AReportTooLargeForAnArrayIsRefusedBeforeReadingTheSeries()
    {
        // The series has enough periods, but the overall score would need 2^32 predictions.
        // An infinite first value makes a missed size check fail before the allocation.
        const int count = 65_536;
        var values = new double[2 * count + 1];
        values[0] = double.PositiveInfinity;
        var series = Series.Create(values);

        Assert.Throws<OverflowException>(() => Backtest.Run(Forecasters.LastValue(), series, count, count, season: 1));
    }

    [Fact]
    public void ArgumentsAreChecked()
    {
        var series = Series.Create(new double[20]);
        var method = Forecasters.LastValue();

        Assert.Throws<ArgumentNullException>("method", () => Backtest.Run(null!, series, 1, 1, 1));
        Assert.Throws<ArgumentNullException>("series", () => Backtest.Run<double>(method, null!, 1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("horizon", () => Backtest.Run(method, series, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("origins", () => Backtest.Run(method, series, 1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("season", () => Backtest.Run(method, series, 1, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => Backtest.Run(method, series, 1, 1, 1, 90));
        Assert.Throws<ArgumentException>("series", () => Backtest.Run(method, series, int.MaxValue, int.MaxValue, 12));
        Assert.Throws<ArgumentException>(
            "series", () => Backtest.Run(method, Series.Create([1, 2, 3, double.PositiveInfinity]), 1, 1, 1));
        Assert.Throws<ArgumentException>(
            "series", () => Backtest.Run(method, Series.Create([1, 2, 3, Missing]), 1, 1, 1));
    }

    [Fact]
    public void TheReportUsesTheCultureItIsGiven()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";

        var report = Backtest.Run(Forecasters.LastValue(), Series.Create([1.0, 2, 4, 5.5]), 1, 1, season: 1);

        Assert.Contains("1,5", report.ToString(culture), StringComparison.Ordinal);
        Assert.Contains("1.5", report.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(9999.25, "9999")]
    [InlineData(9999.75, "10,000")]
    [InlineData(1_234_567, "1,234,567")]
    [InlineData(2e15, "2E+15")]
    public void ALargeErrorIsWrittenInFullUnlessItIsEnormous(double error, string expected)
    {
        var report = Backtest.Run(Forecasters.LastValue(), Series.Create([0, 1, 2, 2 + error]), 1, 1, season: 1);

        Assert.Equal(error, report.Method.Overall.MeanAbsoluteError);
        Assert.Contains($"\nLast value       {expected,5}  ", report.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static Forecaster Create(string name) => name switch
    {
        "Last value" => Forecasters.LastValue(),
        "Last season" => Forecasters.LastSeason(4),
        _ => FunctionForecaster.StraightLine,
    };
}
