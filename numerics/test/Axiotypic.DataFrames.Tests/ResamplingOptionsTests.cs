// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class ResamplingOptionsTests
{
    private static readonly DateTimeOffset[] s_dates = [Utc(2024, 1, 10), Utc(2024, 2, 20), Utc(2024, 4, 3)];

    private static readonly DateTimeOffset[] s_months = [Utc(2024, 1), Utc(2024, 2), Utc(2024, 3), Utc(2024, 4)];

    private static readonly ResamplingOptions s_missing = new() { EmptyPeriodHandling = EmptyPeriodHandling.Missing };

    private static readonly ResamplingOptions s_zero = new() { EmptyPeriodHandling = EmptyPeriodHandling.Zero };

    // -------- Empty periods --------

    [Fact]
    public void EmptyPeriods_Missing_GivesMarchARow()
    {
        var frame = Monthly([10.0, 20, 40], s_missing);

        Assert.Equal(2, frame.Count);
        Assert.Equal(s_months, Periods(frame));
        Assert.Equal([10, 20, double.NaN, 40], Values<double>(frame));
    }

    [Fact]
    public void EmptyPeriods_ByDefault_LeavesMarchOut()
    {
        var frame = Monthly([10.0, 20, 40], new());

        Assert.Equal(2, frame.Count);
        Assert.Equal([Utc(2024, 1), Utc(2024, 2), Utc(2024, 4)], Periods(frame));
        Assert.Equal([10, 20, 40], Values<double>(frame));
    }

    [Fact]
    public void EmptyPeriods_Missing_UsesTheMissingValueOfTheType()
    {
        AssertMarchIsMissing<float>();
        AssertMarchIsMissing<Half>();
        AssertMarchIsMissing<NaFloat<double>>();
        AssertMarchIsMissing<NaInt<int>>();
        AssertMarchIsMissing<NaInt<ulong>>();
    }

    [Fact]
    public void EmptyPeriods_Missing_ThrowsForATypeWithoutAMissingValue()
    {
        AssertMissingThrows<decimal>();
        AssertMissingThrows<int>();
        AssertMissingThrows<byte>();
        AssertMissingThrows<Int128>();
    }

    [Fact]
    public void EmptyPeriods_Missing_NamesThePeriodAndTheRemedy()
    {
        var error = Assert.Throws<OverflowException>(() => Monthly([10m, 20m, 40m], s_missing));

        Assert.Equal(
            "The period that starts on 2024-03-01 has no value, and Decimal cannot represent a missing one. Use a type that can, such as double or NaInt<T>.",
            error.Message);
    }

    [Fact]
    public void EmptyPeriods_Missing_AcceptsDecimalWhenNoPeriodIsEmpty()
    {
        var frame = Resampler.Resample<decimal>(
            s_dates.AsSpan(0, 2), [10m, 20m], ResamplingFrequency.Monthly, ResamplingMethod.Sum, s_missing);

        Assert.Equal([10m, 20m], Values<decimal>(frame));
    }

    [Theory]
    [InlineData(ResamplingMethod.Mean)]
    [InlineData(ResamplingMethod.Sum)]
    [InlineData(ResamplingMethod.First)]
    [InlineData(ResamplingMethod.Last)]
    [InlineData(ResamplingMethod.Min)]
    [InlineData(ResamplingMethod.Max)]
    public void EmptyPeriods_Zero_GivesZeroForEveryMethod(ResamplingMethod method)
    {
        var decimals = Resampler.Resample<decimal>(
            s_dates, [10m, 20m, 40m], ResamplingFrequency.Monthly, method, s_zero);
        var integers = Resampler.Resample<int>(s_dates, [10, 20, 40], ResamplingFrequency.Monthly, method, s_zero);

        Assert.Equal(s_months, Periods(decimals));
        Assert.Equal([10m, 20m, 0m, 40m], Values<decimal>(decimals));
        Assert.Equal([10, 20, 0, 40], Values<int>(integers));
    }

    [Fact]
    public void EmptyPeriods_DoesNotReplaceAMissingObservation()
    {
        var frame = Monthly([10, double.NaN, 40], s_zero);

        Assert.Equal([10, double.NaN, 0, 40], Values<double>(frame));
    }

    [Fact]
    public void EmptyPeriods_WithNoObservations_GivesNoRows()
    {
        var frame = Resampler.Resample<double>(
            ReadOnlySpan<DateTimeOffset>.Empty,
            [],
            ResamplingFrequency.Monthly,
            ResamplingMethod.Sum,
            s_missing with { DataThrough = new(2024, 6, 30) });

        Assert.Empty(Periods(frame));
        Assert.Empty(Complete(frame));
    }

    [Fact]
    public void EmptyPeriods_ForEachDateType_GivesMarchARow()
    {
        DateTime[] times = Array.ConvertAll(s_dates, d => d.DateTime);
        DateTime64[] times64 = Array.ConvertAll(s_dates, d => new DateTime64(d));

        var frame = Resampler.Resample<int>(
            times, [1, 2, 4], ResamplingFrequency.Monthly, ResamplingMethod.Sum, s_zero);
        var frame64 = Resampler.Resample<int>(
            times64, [1, 2, 4], ResamplingFrequency.Monthly, ResamplingMethod.Sum, s_zero);

        Assert.Equal(
            Array.ConvertAll(s_months, m => m.DateTime),
            frame.GetRequiredNamedSeriesWithElementType<DateTime>(Resampler.PeriodSeriesName).ToArray());
        Assert.Equal(
            Array.ConvertAll(s_months, m => new DateTime64(m)),
            frame64.GetRequiredNamedSeriesWithElementType<DateTime64>(Resampler.PeriodSeriesName).ToArray());
        Assert.Equal([1, 2, 0, 4], Values<int>(frame));
        Assert.Equal([1, 2, 0, 4], Values<int>(frame64));
    }

    [Theory]
    [InlineData(ResamplingFrequency.Daily)]
    [InlineData(ResamplingFrequency.Weekly)]
    [InlineData(ResamplingFrequency.Monthly)]
    [InlineData(ResamplingFrequency.Quarterly)]
    [InlineData(ResamplingFrequency.Yearly)]
    public void EveryPeriod_ReachesBothEndsOfTheRangeOfDates(ResamplingFrequency frequency)
    {
        // The first and last weeks and financial years do not fit in the range of dates.
        var length = frequency switch
        {
            ResamplingFrequency.Yearly => 12,
            ResamplingFrequency.Quarterly => 3,
            _ => 1,
        };

        for (var month = 1; month <= 12; month++)
        {
            var options = new ResamplingOptions
            {
                EmptyPeriodHandling = EmptyPeriodHandling.Zero,
                FirstMonthOfYear = month,
                DataThrough = DateOnly.MaxValue,
            };
            var first = Resampler.Resample<double>(
                [DateTimeOffset.MinValue, DateTimeOffset.MinValue.AddDays(800)],
                [1, 2],
                frequency,
                ResamplingMethod.Sum,
                options with { DataThrough = null });
            var last = Resampler.Resample<double>(
                [DateTimeOffset.MaxValue.AddDays(-800), DateTimeOffset.MaxValue],
                [1, 2],
                frequency,
                ResamplingMethod.Sum,
                options);

            foreach (var frame in new[] { first, last })
            {
                var values = Values<double>(frame);

                Assert.Equal(1, values[0]);
                Assert.Equal(2, values[^1]);
                Assert.Equal(3, values.Sum());
                Assert.Equal(Periods(frame).Distinct().Order(), Periods(frame));
            }

            // The last quarter or year is complete only if it ends with December 9999, which ends on a Friday.
            Assert.Equal(DateTimeOffset.MinValue, Periods(first)[0]);
            Assert.All(Complete(last)[..^1], Assert.True);
            Assert.Equal(
                frequency != ResamplingFrequency.Weekly && (month - 1) % length == 0, Complete(last)[^1]);
        }
    }

    // -------- The start of the year --------

    [Fact]
    public void FirstMonthOfYear_April_PutsMarchInTheYearBefore()
    {
        DateTimeOffset[] dates = [Utc(2024, 3, 31), Utc(2024, 4, 1), Utc(2025, 3, 31), Utc(2025, 4, 1)];

        var frame = Resampler.Resample<int>(
            dates, [1, 2, 4, 8], ResamplingFrequency.Yearly, ResamplingMethod.Sum, new() { FirstMonthOfYear = 4 });

        Assert.Equal([Utc(2023, 4), Utc(2024, 4), Utc(2025, 4)], Periods(frame));
        Assert.Equal([1, 6, 8], Values<int>(frame));
    }

    [Fact]
    public void FirstMonthOfYear_February_MovesTheQuarters()
    {
        DateTimeOffset[] dates = [Utc(2024, 1, 31), Utc(2024, 2, 1), Utc(2024, 4, 30), Utc(2024, 5, 1)];

        var frame = Resampler.Resample<int>(
            dates, [1, 2, 4, 8], ResamplingFrequency.Quarterly, ResamplingMethod.Sum, new() { FirstMonthOfYear = 2 });

        Assert.Equal([Utc(2023, 11), Utc(2024, 2), Utc(2024, 5)], Periods(frame));
        Assert.Equal([1, 6, 8], Values<int>(frame));
    }

    [Theory]
    [InlineData(ResamplingFrequency.Daily)]
    [InlineData(ResamplingFrequency.Weekly)]
    [InlineData(ResamplingFrequency.Monthly)]
    public void FirstMonthOfYear_DoesNotMoveShorterPeriods(ResamplingFrequency frequency)
    {
        var expected = Resampler.Resample<int>(s_dates, [1, 2, 4], frequency, ResamplingMethod.Sum);
        var actual = Resampler.Resample<int>(
            s_dates, [1, 2, 4], frequency, ResamplingMethod.Sum, new() { FirstMonthOfYear = 4 });

        Assert.Equal(Periods(expected), Periods(actual));
        Assert.Equal(Values<int>(expected), Values<int>(actual));
    }

    // -------- How far the data runs --------

    [Fact]
    public void DataThrough_BeforeTheEndOfTheLastPeriod_ReportsItAsIncomplete()
    {
        var frame = Monthly([10.0, 20, 40], s_missing with { DataThrough = new(2024, 4, 29) });

        Assert.Equal(3, frame.Count);
        Assert.Equal(s_months, Periods(frame));
        Assert.Equal([true, true, true, false], Complete(frame));
    }

    [Fact]
    public void DataThrough_OnTheLastDayOfThePeriod_ReportsItAsComplete()
    {
        // The last observation is on 3 April, and April is still complete.
        var frame = Monthly([10.0, 20, 40], new() { DataThrough = new(2024, 4, 30) });

        Assert.Equal([Utc(2024, 1), Utc(2024, 2), Utc(2024, 4)], Periods(frame));
        Assert.Equal([true, true, true], Complete(frame));
    }

    [Fact]
    public void DataThrough_BeforeTheLastObservations_ReportsTheirPeriodsAsIncomplete()
    {
        var frame = Monthly([10.0, 20, 40], new() { DataThrough = new(2024, 2, 28) });

        Assert.Equal([true, false, false], Complete(frame));
    }

    [Fact]
    public void DataThrough_AfterTheLastObservation_AddsTheEmptyPeriodsThatFollow()
    {
        var through = new DateOnly(2024, 6, 1);
        var every = Monthly([10.0, 20, 40], s_missing with { DataThrough = through });
        var observed = Monthly([10.0, 20, 40], new() { DataThrough = through });

        Assert.Equal([.. s_months, Utc(2024, 5), Utc(2024, 6)], Periods(every));
        Assert.Equal([10, 20, double.NaN, 40, double.NaN, double.NaN], Values<double>(every));
        Assert.Equal([true, true, true, true, true, false], Complete(every));
        Assert.Equal([Utc(2024, 1), Utc(2024, 2), Utc(2024, 4)], Periods(observed));
        Assert.Equal([true, true, true], Complete(observed));
    }

    // -------- Invalid options and data frames --------

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    [InlineData(-1)]
    public void FirstMonthOfYear_OutsideTheYear_Throws(int month)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Monthly([1, 2, 3], new() { FirstMonthOfYear = month }));
    }

    [Fact]
    public void Options_ThatAreNullOrUndefined_Throw()
    {
        _ = Assert.Throws<ArgumentNullException>("options", () => Monthly([1, 2, 3], null!));
        _ = Assert.Throws<NotSupportedException>(() => Monthly([1, 2, 3], new() { EmptyPeriodHandling = (EmptyPeriodHandling)9 }));
    }

    [Fact]
    public void DataFrame_Resample_PassesTheOptionsOn()
    {
        var source = ReadOnlyDataFrame.Create(
            [ReadOnlySeries.Create(s_dates, "date"), ReadOnlySeries.Create([10.0, 20, 40], "income")]);

        var frame = source.Resample<double>(
            "date",
            "income",
            ResamplingFrequency.Monthly,
            ResamplingMethod.Sum,
            s_zero with { DataThrough = new(2024, 4, 3) });

        Assert.Equal(s_months, Periods(frame));
        Assert.Equal([10, 20, 0, 40], Values<double>(frame));
        Assert.Equal([true, true, true, false], Complete(frame));
    }

    private static void AssertMarchIsMissing<T>()
        where T : struct, INumber<T>
    {
        var values = Values<T>(Monthly([T.One, T.One, T.One], s_missing));

        Assert.Equal([false, false, true, false], Array.ConvertAll(values, T.IsNaN));
    }

    private static void AssertMissingThrows<T>()
        where T : struct, INumber<T>
    {
        var error = Assert.Throws<OverflowException>(() => Monthly([T.One, T.One, T.One], s_missing));

        Assert.Contains("NaInt<T>", error.Message, StringComparison.Ordinal);
    }

    private static ReadOnlyDataFrame Monthly<T>(T[] values, ResamplingOptions options)
        where T : struct, INumber<T>
    {
        return Resampler.Resample<T>(s_dates, values, ResamplingFrequency.Monthly, ResamplingMethod.Sum, options);
    }

    private static DateTimeOffset Utc(int year, int month, int day = 1)
    {
        return new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero);
    }

    private static DateTimeOffset[] Periods(ReadOnlyDataFrame frame)
    {
        return frame.GetRequiredNamedSeriesWithElementType<DateTimeOffset>(Resampler.PeriodSeriesName).ToArray();
    }

    private static T[] Values<T>(ReadOnlyDataFrame frame)
        where T : IEquatable<T>
    {
        return frame.GetRequiredNamedSeriesWithElementType<T>(Resampler.ValueSeriesName).ToArray();
    }

    private static bool[] Complete(ReadOnlyDataFrame frame)
    {
        return frame.GetRequiredNamedSeriesWithElementType<bool>(Resampler.CompleteSeriesName).ToArray();
    }
}
