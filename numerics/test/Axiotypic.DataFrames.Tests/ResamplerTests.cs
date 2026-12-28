// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.DataFrames;

public sealed class ResamplerTests
{
    [Fact]
    public void Resample_WithEmpty_ShouldReturnEmpty()
    {
        var frequency = ResamplingFrequency.Daily;
        var method = ResamplingMethod.Mean;

        var result = Resampler.Resample<int>((ReadOnlySpan<DateTimeOffset>)[], [], frequency, method);

        Assert.All(result, s => Assert.True(s.IsEmpty));
    }

    [Fact]
    public void Resample_WithSingleValue_ShouldReturnSingleValue()
    {
        var frequency = ResamplingFrequency.Daily;
        var method = ResamplingMethod.Mean;

        int[] values = [1];
        DateTimeOffset[] dates = [new DateTimeOffset(2023, 10, 1, 0, 0, 0, TimeSpan.Zero)];

        var result = Resampler.Resample(dates, values, frequency, method);

        var period = result["period"] as ReadOnlySeries<DateTimeOffset>;
        var sample = result["value"] as ReadOnlySeries<int>;

        Assert.Equal(1, period?.Length);
        Assert.Equal(1, sample?.Length);

        Assert.Equal(dates[0], period![0]);
        Assert.Equal(values[0], sample![0]);
    }

    [Fact]
    public void Resample_Daily()
    {
        var frequency = ResamplingFrequency.Daily;
        var method = ResamplingMethod.Mean;

        int[] values = [1, 2, 3, 4, 5];
        DateTimeOffset[] dates = [
            new DateTimeOffset(2023, 10, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2023, 10, 1, 12, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2023, 10, 2, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2023, 10, 2, 12, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2023, 10, 3, 0, 0, 0, TimeSpan.Zero)
        ];

        var result = Resampler.Resample(dates, values, frequency, method);

        var period = result["period"] as ReadOnlySeries<DateTimeOffset>;
        var sample = result["value"] as ReadOnlySeries<int>;

        Assert.Equal(3, period?.Length);
        Assert.Equal(3, sample?.Length);

        Assert.Equal(new DateTimeOffset(2023, 10, 1, 0, 0, 0, TimeSpan.Zero), period![0]);
        Assert.Equal(1, sample![0]); // The integer mean truncates 1.5 to 1.
        Assert.Equal(new DateTimeOffset(2023, 10, 2, 0, 0, 0, TimeSpan.Zero), period![1]);
        Assert.Equal(3, sample![1]);
        Assert.Equal(new DateTimeOffset(2023, 10, 3, 0, 0, 0, TimeSpan.Zero), period![2]);
        Assert.Equal(5, sample![2]); // Single value for the third day
    }

    [Fact]
    public void Resample_NormalizesOffsetsToUtcAndHandlesMinValueBoundary()
    {
        DateTimeOffset[] offsetDates =
        [
            new DateTimeOffset(2023, 10, 1, 23, 30, 0, TimeSpan.FromHours(-2)), // 2023-10-02T01:30Z
            new DateTimeOffset(2023, 10, 2, 2, 0, 0, TimeSpan.Zero),            // 2023-10-02T02:00Z
        ];
        int[] values = [10, 20];

        var utcBinned = Resampler.Resample(offsetDates, values, ResamplingFrequency.Daily, ResamplingMethod.Sum);
        var period = Assert.IsType<ReadOnlySeries<DateTimeOffset>>(utcBinned["period"]);
        var sample = Assert.IsType<ReadOnlySeries<int>>(utcBinned["value"]);
        Assert.Equal(1, period.Length);
        Assert.Equal(new DateTimeOffset(2023, 10, 2, 0, 0, 0, TimeSpan.Zero), period[0]);
        Assert.Equal(30, sample[0]);

        DateTime[] minDates = [DateTime.MinValue];
        int[] minValues = [42];
        var minWeekly = Resampler.Resample(minDates, minValues, ResamplingFrequency.Weekly, ResamplingMethod.First);
        var minPeriod = Assert.IsType<ReadOnlySeries<DateTime>>(minWeekly["period"]);
        Assert.Equal(DateTime.MinValue, minPeriod[0]);
    }

    [Fact]
    public void Resample_MeanOfValuesWhoseSumOverflows_IsFinite()
    {
        Assert.Equal([1e308, 3.0], DailyMeans([1e308, 1e308, 1e308], [2.0, 4.0]));
        Assert.Equal([3e38f, 3f], DailyMeans([3e38f, 3e38f, 3e38f], [2f, 4f]));
        Assert.Equal([(Half)60000, (Half)3], DailyMeans([(Half)60000, (Half)60000], [(Half)2, (Half)4]));
        Assert.Equal(
            [new NaFloat<Half>((Half)60000)],
            DailyMeans([new NaFloat<Half>((Half)60000), new NaFloat<Half>((Half)60000)]));
    }

    [Fact]
    public void Resample_SumOfFiniteValues_IsNeverMissing()
    {
        // A running sum for each vector lane would overflow in both directions, and their total would be NaN.
        double[] values = [.. Enumerable.Range(0, 64).Select(i => i % 2 == 0 ? 1e308 : -1e308)];
        var dates = Enumerable.Repeat(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), values.Length).ToArray();

        var frame = Resampler.Resample<double>(dates, values, ResamplingFrequency.Daily, ResamplingMethod.Sum);

        Assert.Equal([0.0], Assert.IsType<ReadOnlySeries<double>>(frame[Resampler.ValueSeriesName]).ToArray());
    }

    [Fact]
    public void Resample_MeanOfManyNarrowValues_IsNotLimitedByTheirPrecision()
    {
        // The total is 500,000, and the largest Half is 65,504.
        Assert.Equal([(Half)100], DailyMeans(Enumerable.Repeat((Half)100, 5_000).ToArray()));
    }

    [Fact]
    public void Resample_MeanOfMissingOrInfiniteValues_AffectsOnlyTheirPeriod()
    {
        Assert.Equal([double.NaN, 3.0], DailyMeans([1.0, double.NaN], [2.0, 4.0]));
        Assert.Equal([double.PositiveInfinity, 3.0], DailyMeans([1.0, double.PositiveInfinity], [2.0, 4.0]));
        Assert.Equal(
            [double.NaN, 3.0], DailyMeans([double.NegativeInfinity, double.PositiveInfinity], [2.0, 4.0]));
    }

    [Theory]
    [InlineData(ResamplingFrequency.Daily)]
    [InlineData(ResamplingFrequency.Weekly)]
    [InlineData(ResamplingFrequency.Monthly)]
    [InlineData(ResamplingFrequency.Quarterly)]
    [InlineData(ResamplingFrequency.Yearly)]
    public void Resample_GroupsRandomDatesLikeAPeriodFoundForEachRow(ResamplingFrequency frequency)
    {
        var instants = SortedInstants(new Pcg64Dxsm(2718));

        AssertGroups(
            Array.ConvertAll(instants, ticks => new DateTime(ticks)),
            date => date, start => start, frequency);
        AssertGroups(
            instants.Select(WithOffset).ToArray(),
            date => date.UtcDateTime, start => new DateTimeOffset(start, TimeSpan.Zero), frequency);
        AssertGroups(
            Array.ConvertAll(instants, ticks => new DateTime64(new DateTimeOffset(ticks, TimeSpan.Zero))),
            date => date.UtcDateTime, start => new DateTime64(new DateTimeOffset(start, TimeSpan.Zero)), frequency);
    }

    // Both ends of the range, leap years, repeated instants, and the first and last tick of many days.
    private static long[] SortedInstants(Pcg64Dxsm rng)
    {
        var last = DateTime.MaxValue.Ticks;
        List<long> instants = [0, 0, 1, last - 1, last, last];
        long[] centers =
        [
            0, new DateTime(1900, 2, 28).Ticks, new DateTime(2000, 2, 28).Ticks, new DateTime(2023, 12, 31).Ticks, last,
        ];

        foreach (var center in centers)
        {
            foreach (var days in new[] { 3, 60, 1500 })
            {
                for (var i = 0; i < 150; i++)
                {
                    var ticks = center + rng.NextInt64(-days * TimeSpan.TicksPerDay, days * TimeSpan.TicksPerDay);
                    var midnight = ticks - (ticks % TimeSpan.TicksPerDay);
                    instants.AddRange([ticks, ticks, midnight - 1, midnight]);
                }
            }
        }

        return [.. instants.Where(ticks => ticks >= 0 && ticks <= last).Order()];
    }

    private static DateTimeOffset WithOffset(long ticks, int index)
    {
        // The local time must also be in range.
        var offset = TimeSpan.FromMinutes((index * 37 % 1681) - 840);
        return ticks + offset.Ticks >= 0 && ticks + offset.Ticks <= DateTime.MaxValue.Ticks
            ? new DateTimeOffset(ticks, TimeSpan.Zero).ToOffset(offset)
            : new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    private static void AssertGroups<TDate>(
        TDate[] dates, Func<TDate, DateTime> toUtc, Func<DateTime, TDate> toPeriod, ResamplingFrequency frequency)
        where TDate : IEquatable<TDate>
    {
        // The row numbers of the first and last value show exactly which rows each period holds.
        var rows = Enumerable.Range(0, dates.Length).ToArray();
        var groups = rows.GroupBy(row => PeriodStart(toUtc(dates[row]), frequency)).ToArray();

        var first = Resample(ResamplingMethod.First);
        var last = Resample(ResamplingMethod.Last);

        Assert.Equal(
            groups.Select(group => toPeriod(group.Key)),
            Assert.IsType<ReadOnlySeries<TDate>>(first[Resampler.PeriodSeriesName]).ToArray());
        Assert.Equal(
            groups.Select(group => group.First()),
            Assert.IsType<ReadOnlySeries<int>>(first[Resampler.ValueSeriesName]).ToArray());
        Assert.Equal(
            groups.Select(group => group.Last()),
            Assert.IsType<ReadOnlySeries<int>>(last[Resampler.ValueSeriesName]).ToArray());

        ReadOnlyDataFrame Resample(ResamplingMethod method) => dates switch
        {
            DateTime[] values => Resampler.Resample<int>(values, rows, frequency, method),
            DateTimeOffset[] values => Resampler.Resample<int>(values, rows, frequency, method),
            DateTime64[] values => Resampler.Resample<int>(values, rows, frequency, method),
            _ => throw new ArgumentException("Unexpected date type.", nameof(dates)),
        };
    }

    private static DateTime PeriodStart(DateTime date, ResamplingFrequency frequency)
    {
        var start = DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified);

        // Step back a day at a time, stopping at the first date that can be represented.
        while (start > DateTime.MinValue && !StartsPeriod(start))
        {
            start = start.AddDays(-1);
        }

        return start;

        bool StartsPeriod(DateTime day) => frequency switch
        {
            ResamplingFrequency.Daily => true,
            ResamplingFrequency.Weekly => day.DayOfWeek == DayOfWeek.Sunday,
            ResamplingFrequency.Monthly => day.Day == 1,
            ResamplingFrequency.Quarterly => day.Day == 1 && (day.Month - 1) % 3 == 0,
            ResamplingFrequency.Yearly => day.DayOfYear == 1,
            _ => throw new ArgumentOutOfRangeException(nameof(frequency)),
        };
    }

    private static T[] DailyMeans<T>(params T[][] days)
        where T : struct, INumber<T>
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        DateTimeOffset[] dates = [.. days.SelectMany((day, i) => day.Select(_ => start.AddDays(i)))];
        T[] values = [.. days.SelectMany(day => day)];

        var frame = Resampler.Resample(dates, values, ResamplingFrequency.Daily, ResamplingMethod.Mean);

        return Assert.IsType<ReadOnlySeries<T>>(frame[Resampler.ValueSeriesName]).AsReadOnlySpan().ToArray();
    }
}
