// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public sealed class PeriodSequenceTests
{
    [Fact]
    public void OneRowForEachMonthIsAccepted()
    {
        // The dates lie anywhere in their months, and the year changes.
        DateTime[] dates = [new(2023, 11, 30), new(2023, 12, 1), new(2024, 1, 31, 23, 59, 59), new(2024, 2, 1)];
        var periods = PeriodSequence.Create(dates, ResamplingFrequency.Monthly);
        Assert.Equal(4, periods.Count);
        Assert.Equal(ResamplingFrequency.Monthly, periods.Frequency);
    }

    [Theory]
    [InlineData("2024-01-10", "2024-02-20", "2024-04-03", "Row 2 skips a period. Its period starts on 2024-04-01, and that of row 1 starts on 2024-02-01.")]
    [InlineData("2024-01-10", "2024-03-20", "2024-02-03", "Row 1 skips a period. Its period starts on 2024-03-01, and that of row 0 starts on 2024-01-01.")]
    [InlineData("2024-02-10", "2024-01-20", "2024-03-03", "Row 1 is out of order. Its period starts on 2024-01-01, and that of row 0 starts on 2024-02-01.")]
    [InlineData("2024-01-10", "2024-02-20", "2024-02-21", "Row 2 repeats a period. Its period starts on 2024-02-01, and that of row 1 starts on 2024-02-01.")]
    [InlineData("2024-01-10", "2024-02-20", "2025-03-03", "Row 2 skips a period. Its period starts on 2025-03-01, and that of row 1 starts on 2024-02-01.")]
    public void ABreakInTheOrderIsRefusedAndNamed(string first, string second, string third, string message)
    {
        DateTime[] dates = [Parse(first), Parse(second), Parse(third)];
        var error = Assert.Throws<ArgumentException>("dates", () => PeriodSequence.Create(dates, ResamplingFrequency.Monthly));
        Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ResamplingFrequency.Daily, "2024-02-28", "2024-02-29", "2024-03-02")]
    [InlineData(ResamplingFrequency.Weekly, "2024-03-02", "2024-03-03", "2024-03-17")]
    [InlineData(ResamplingFrequency.Quarterly, "2023-12-31", "2024-01-01", "2024-07-01")]
    [InlineData(ResamplingFrequency.Yearly, "2023-12-31", "2024-01-01", "2026-01-01")]
    public void EveryFrequencyUsesItsOwnPeriods(ResamplingFrequency frequency, string first, string next, string late)
    {
        Assert.Equal(2, PeriodSequence.Create([Parse(first), Parse(next)], frequency).Count);
        Assert.Throws<ArgumentException>("dates", () => PeriodSequence.Create([Parse(first), Parse(next), Parse(late)], frequency));
    }

    [Fact]
    public void FirstDaysOfFiscalQuartersFollowEachOther()
    {
        DateTime[] dates = [new(2024, 2, 1), new(2024, 5, 1), new(2024, 8, 1), new(2024, 11, 1), new(2025, 2, 1)];
        Assert.Equal(5, PeriodSequence.Create(dates, ResamplingFrequency.Quarterly).Count);
    }

    [Theory]
    [InlineData("Europe/London", 0, 1)]
    [InlineData("America/New_York", -5, -4)]
    public void LocalMidnightsCountByTheDateAsWritten(string zone, int winter, int summer)
    {
        // The clocks change in March and again in October or November. In UTC, some of these are in the month before.
        DateTimeOffset[] months = [.. Enumerable.Range(1, 12).Select(month => Midnight(month, 1))];
        Assert.Equal(12, PeriodSequence.Create(months, ResamplingFrequency.Monthly).Count);
        for (var missing = 1; missing < 11; missing++)
        {
            DateTimeOffset[] gap = [.. months.Where((_, i) => i != missing)];
            var error = Assert.Throws<ArgumentException>("dates", () => PeriodSequence.Create(gap, ResamplingFrequency.Monthly));
            Assert.StartsWith($"Row {missing} skips a period.", error.Message, StringComparison.Ordinal);
        }

        foreach (var month in new[] { 3, 10, 11 })
        {
            DateTimeOffset[] days = [.. Enumerable.Range(1, 30).Select(day => Midnight(month, day))];
            Assert.Equal(30, PeriodSequence.Create(days, ResamplingFrequency.Daily).Count);
            DateTimeOffset[] gap = [.. days.Where((_, i) => i != 9)];
            Assert.Throws<ArgumentException>("dates", () => PeriodSequence.Create(gap, ResamplingFrequency.Daily));
        }

        DateTimeOffset Midnight(int month, int day)
        {
            // The dates of the changes in 2024, without the time zone data of the machine.
            var (start, end) = zone == "Europe/London"
                ? (new DateTime(2024, 3, 31, 1, 0, 0), new DateTime(2024, 10, 27, 2, 0, 0))
                : (new DateTime(2024, 3, 10, 2, 0, 0), new DateTime(2024, 11, 3, 2, 0, 0));
            var local = new DateTime(2024, month, day);
            return new(local, TimeSpan.FromHours(local >= start && local < end ? summer : winter));
        }
    }

    [Fact]
    public void AnInstantWithoutAnOffsetUsesItsUtcPeriod()
    {
        // At two hours ahead of UTC, 01:00 on 1 February is still 31 January in UTC.
        DateTimeOffset[] dates = [new(2024, 1, 15, 0, 0, 0, TimeSpan.Zero), new(2024, 2, 1, 1, 0, 0, TimeSpan.FromHours(2))];
        Assert.Equal(2, PeriodSequence.Create(dates, ResamplingFrequency.Monthly).Count);
        DateTime64[] exact = [.. dates.Select(DateTime64.FromDateTimeOffset)];
        Assert.Throws<ArgumentException>("dates", () => PeriodSequence.Create(exact, ResamplingFrequency.Monthly));
    }

    [Fact]
    public void ThePeriodsOfTheResamplerAreRefusedOnlyWhenOneIsLeftOut()
    {
        DateTime[] dates = [new(2024, 1, 10), new(2024, 2, 20), new(2024, 4, 3)];
        Assert.Throws<ArgumentException>("dates", () => Periods(EmptyPeriodHandling.Omit));
        Assert.Equal(4, Periods(EmptyPeriodHandling.Zero).Count);

        PeriodSequence Periods(EmptyPeriodHandling empty)
        {
            var months = Resampler.Resample<double>(dates, [10, 20, 40], ResamplingFrequency.Monthly,
                ResamplingMethod.Sum, new ResamplingOptions { EmptyPeriodHandling = empty });
            var starts = (IReadOnlySeries<DateTime>)months[Resampler.PeriodSeriesName]!;
            return PeriodSequence.Create(starts.AsReadOnlySpan(), ResamplingFrequency.Monthly);
        }
    }

    [Fact]
    public void NoDatesAndUnknownFrequenciesAreRefused()
    {
        Assert.Throws<ArgumentException>("dates", () => PeriodSequence.Create(Array.Empty<DateTime>(), ResamplingFrequency.Daily));
        Assert.Throws<NotSupportedException>(() => PeriodSequence.Create([new DateTime(2024, 1, 1)], (ResamplingFrequency)9));
    }

    private static DateTime Parse(string date) => DateOnly.ParseExact(date, "O").ToDateTime(TimeOnly.MinValue);
}
