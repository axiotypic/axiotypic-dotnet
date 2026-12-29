// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public class CoverageDataResamplerTests
{
    // Wednesday, Thursday and Friday of one week, the Sunday and Monday of the next, and a day in the next year.
    private static readonly DateTimeOffset[] s_dates =
    [
        Utc(2024, 2, 28, 10),
        Utc(2024, 2, 29, 23),
        Utc(2024, 3, 1, 0),
        Utc(2024, 3, 3, 12),
        Utc(2024, 3, 4, 6),
        Utc(2025, 1, 1, 0),
    ];

    private static readonly double[] s_values = [2, 1, 5, 3, 4, 6];

    public static TheoryData<ResamplingFrequency, DateTimeOffset[], double[]> Frequencies => new()
    {
        {
            ResamplingFrequency.Daily,
            [Utc(2024, 2, 28), Utc(2024, 2, 29), Utc(2024, 3, 1), Utc(2024, 3, 3), Utc(2024, 3, 4), Utc(2025, 1, 1)],
            [2, 1, 5, 3, 4, 6]
        },
        {
            // Weeks start on Sunday.
            ResamplingFrequency.Weekly,
            [Utc(2024, 2, 25), Utc(2024, 3, 3), Utc(2024, 12, 29)],
            [8, 7, 6]
        },
        {
            ResamplingFrequency.Monthly,
            [Utc(2024, 2, 1), Utc(2024, 3, 1), Utc(2025, 1, 1)],
            [3, 12, 6]
        },
        {
            ResamplingFrequency.Yearly,
            [Utc(2024, 1, 1), Utc(2025, 1, 1)],
            [15, 6]
        },
        {
            ResamplingFrequency.Quarterly,
            [Utc(2024, 1, 1), Utc(2025, 1, 1)],
            [15, 6]
        },
    };

    // The months hold [2, 1], [5, 3, 4] and [6].
    public static TheoryData<ResamplingMethod, double[]> Methods => new()
    {
        { ResamplingMethod.Mean, [1.5, 4, 6] },
        { ResamplingMethod.Sum, [3, 12, 6] },
        { ResamplingMethod.First, [2, 5, 6] },
        { ResamplingMethod.Last, [1, 4, 6] },
        { ResamplingMethod.Min, [1, 3, 6] },
        { ResamplingMethod.Max, [2, 5, 6] },
    };

    public static TheoryData<ResamplingFrequency, ResamplingMethod> FrequenciesAndMethods
    {
        get
        {
            var data = new TheoryData<ResamplingFrequency, ResamplingMethod>();

            foreach (var frequency in Enum.GetValues<ResamplingFrequency>())
            {
                foreach (var method in Enum.GetValues<ResamplingMethod>())
                {
                    data.Add(frequency, method);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Frequencies))]
    public void Resample_GroupsByThePeriodOfEachFrequency(
        ResamplingFrequency frequency,
        DateTimeOffset[] expectedPeriods,
        double[] expectedSums)
    {
        var result = Resampler.Resample<double>(s_dates, s_values, frequency, ResamplingMethod.Sum);

        Assert.Equal(expectedPeriods, Periods<DateTimeOffset>(result));
        Assert.Equal(expectedSums, Values<double>(result));
        Assert.All(Periods<DateTimeOffset>(result), static period => Assert.Equal(TimeSpan.Zero, period.Offset));
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public void Resample_AggregatesEachPeriodWithTheMethod(ResamplingMethod method, double[] expected)
    {
        var result = Resampler.Resample<double>(s_dates, s_values, ResamplingFrequency.Monthly, method);

        Assert.Equal(expected, Values<double>(result));
    }

    [Theory]
    [MemberData(nameof(FrequenciesAndMethods))]
    public void Resample_WithNoInput_ReturnsEmptyPeriodAndValueSeries(ResamplingFrequency frequency, ResamplingMethod method)
    {
        var result = Resampler.Resample<float>(ReadOnlySpan<DateTimeOffset>.Empty, [], frequency, method);

        Assert.Equal(2, result.Count);
        Assert.Equal(Resampler.PeriodSeriesName, result[0].Name);
        Assert.Equal(Resampler.ValueSeriesName, result[1].Name);
        Assert.Empty(Periods<DateTimeOffset>(result));
        Assert.Empty(Values<float>(result));
        Assert.Empty(result.Rows);
    }

    [Theory]
    [MemberData(nameof(FrequenciesAndMethods))]
    public void Resample_WithASinglePoint_ReturnsItsPeriodAndItsValue(ResamplingFrequency frequency, ResamplingMethod method)
    {
        // A Thursday.
        DateTimeOffset[] dates = [new(2024, 8, 15, 13, 30, 0, TimeSpan.Zero)];
        int[] values = [42];

        var result = Resampler.Resample<int>(dates, values, frequency, method);

        var expectedPeriod = frequency switch
        {
            ResamplingFrequency.Daily => Utc(2024, 8, 15),
            ResamplingFrequency.Weekly => Utc(2024, 8, 11),
            ResamplingFrequency.Monthly => Utc(2024, 8, 1),
            ResamplingFrequency.Quarterly => Utc(2024, 7, 1),
            _ => Utc(2024, 1, 1),
        };
        Assert.Equal([expectedPeriod], Periods<DateTimeOffset>(result));
        Assert.Equal([42], Values<int>(result));
    }

    [Fact]
    public void Resample_Mean_RejectsIntegerOverflow()
    {
        DateTimeOffset[] dates = [DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch];

        _ = Assert.Throws<OverflowException>(
            () => Resampler.Resample<int>(dates, [int.MaxValue, 1], ResamplingFrequency.Daily, ResamplingMethod.Mean));
    }

    [Fact]
    public void Resample_Sum_RejectsIntegerOverflow()
    {
        RejectsOverflow<sbyte>();
        RejectsOverflow<byte>();
        RejectsOverflow<short>();
        RejectsOverflow<ushort>();
        RejectsOverflow<int>();
        RejectsOverflow<uint>();
        RejectsOverflow<long>();
        RejectsOverflow<ulong>();
        RejectsOverflow<Int128>();
        RejectsOverflow<UInt128>();
        RejectsOverflow<NaInt<int>>();
        RejectsOverflow<NaInt<long>>();

        static void RejectsOverflow<T>()
            where T : struct, INumber<T>, IMinMaxValue<T>
        {
            // The first day reaches the largest value, which still fits.
            DateTimeOffset[] dates = [Utc(2024, 1, 1, 1), Utc(2024, 1, 1, 2), Utc(2024, 1, 2, 1), Utc(2024, 1, 2, 2)];
            var fits = Resampler.Resample<T>(
                dates, [T.MaxValue - T.One, T.One, T.One, T.One], ResamplingFrequency.Daily, ResamplingMethod.Sum);

            Assert.Equal([T.MaxValue, T.One + T.One], Values<T>(fits));

            _ = Assert.Throws<OverflowException>(() => Resampler.Resample<T>(
                dates, [T.One, T.One, T.MaxValue, T.One + T.One], ResamplingFrequency.Daily, ResamplingMethod.Sum));
        }
    }

    [Fact]
    public void Resample_Sum_RejectsIntegersThatPassTheSmallestValue()
    {
        DateTimeOffset[] dates = [DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch];

        _ = Assert.Throws<OverflowException>(
            () => Resampler.Resample<int>(dates, [int.MinValue, -1], ResamplingFrequency.Daily, ResamplingMethod.Sum));
    }

    [Fact]
    public void Resample_Mean_OfIntegers_Truncates()
    {
        DateTimeOffset[] dates = [Utc(2024, 1, 1, 1), Utc(2024, 1, 1, 2), Utc(2024, 1, 2, 1)];
        int[] values = [1, 2, 7];

        var result = Resampler.Resample<int>(dates, values, ResamplingFrequency.Daily, ResamplingMethod.Mean);

        Assert.Equal([1, 7], Values<int>(result));
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(1, 2)]
    [InlineData(0, 1)]
    public void Resample_WithDifferentNumbersOfDatesAndValues_ThrowsArgumentException(int dates, int values)
    {
        var ex = Assert.Throws<ArgumentException>(
            () => Resampler.Resample<int>(new DateTimeOffset[dates], new int[values], ResamplingFrequency.Daily, ResamplingMethod.Sum));

        Assert.Equal("`dates` and `values` must have the same length.", ex.Message);
        _ = Assert.Throws<ArgumentException>(
            () => Resampler.Resample<int>(new DateTime[dates], new int[values], ResamplingFrequency.Daily, ResamplingMethod.Sum));
        _ = Assert.Throws<ArgumentException>(
            () => Resampler.Resample<int>(new DateTime64[dates], new int[values], ResamplingFrequency.Daily, ResamplingMethod.Sum));
    }

    [Fact]
    public void Resample_WithNoInput_StillRejectsUndefinedOptions()
    {
        DateTimeOffset[] dates = [];

        _ = Assert.Throws<NotSupportedException>(
            () => Resampler.Resample<int>(dates, [], ResamplingFrequency.Daily, (ResamplingMethod)99));
        _ = Assert.Throws<NotSupportedException>(
            () => Resampler.Resample<int>(dates, [], (ResamplingFrequency)99, ResamplingMethod.Sum));
    }

    [Theory]
    [InlineData(ResamplingFrequency.Daily)]
    [InlineData(ResamplingFrequency.Yearly)]
    public void Resample_RejectsOutOfOrderInstantsEvenInOnePeriod(ResamplingFrequency frequency)
    {
        DateTimeOffset[] dates = [Utc(2024, 1, 1), Utc(2024, 1, 2), Utc(2024, 1, 1)];

        var error = Assert.Throws<ArgumentException>(
            () => Resampler.Resample<int>(dates, [1, 2, 3], frequency, ResamplingMethod.First));

        Assert.Equal("dates", error.ParamName);
    }

    [Fact]
    public void Resample_WithAnUndefinedMethod_ThrowsNotSupportedException()
    {
        var ex = Assert.Throws<NotSupportedException>(
            () => Resampler.Resample<int>([DateTimeOffset.UnixEpoch], [1], ResamplingFrequency.Daily, (ResamplingMethod)99));

        Assert.Equal("Unsupported method: 99", ex.Message);
    }

    [Fact]
    public void Resample_WithAnUndefinedFrequency_ThrowsNotSupportedException()
    {
        var ex = Assert.Throws<NotSupportedException>(
            () => Resampler.Resample<int>([DateTimeOffset.UnixEpoch], [1], (ResamplingFrequency)99, ResamplingMethod.Sum));

        Assert.Equal("Unsupported frequency: 99", ex.Message);
    }

    [Fact]
    public void Resample_GroupsByTheUtcPeriod_NotTheLocalOne()
    {
        // 05:00 on 1 January 2024 at +10:00 is 19:00 on 31 December 2023 in UTC.
        DateTimeOffset[] dates = [new(2024, 1, 1, 5, 0, 0, TimeSpan.FromHours(10)), Utc(2023, 12, 31, 23)];
        int[] values = [1, 2];

        var yearly = Resampler.Resample<int>(dates, values, ResamplingFrequency.Yearly, ResamplingMethod.Sum);
        var monthly = Resampler.Resample<int>(dates, values, ResamplingFrequency.Monthly, ResamplingMethod.Sum);

        Assert.Equal([Utc(2023, 1, 1)], Periods<DateTimeOffset>(yearly));
        Assert.Equal([3], Values<int>(yearly));
        Assert.Equal([Utc(2023, 12, 1)], Periods<DateTimeOffset>(monthly));
        Assert.Equal(TimeSpan.Zero, Periods<DateTimeOffset>(monthly)[0].Offset);
    }

    [Fact]
    public void Resample_Weekly_AtTheStartOfTime_UsesTheMinimumValueAsThePeriod()
    {
        // 1 January 0001 is a Monday, so the Sunday that starts its week cannot be represented.
        DateTimeOffset[] dates = [DateTimeOffset.MinValue, DateTimeOffset.MinValue.AddDays(5), DateTimeOffset.MinValue.AddDays(6)];
        int[] values = [1, 2, 4];

        var result = Resampler.Resample<int>(dates, values, ResamplingFrequency.Weekly, ResamplingMethod.Sum);

        Assert.Equal([DateTimeOffset.MinValue, DateTimeOffset.MinValue.AddDays(6)], Periods<DateTimeOffset>(result));
        Assert.Equal([3, 4], Values<int>(result));
    }

    [Fact]
    public void Resample_DateTime64_ReturnsDateTime64Periods()
    {
        DateTime64[] dates = [.. s_dates.Select(static date => new DateTime64(date))];

        var monthly = Resampler.Resample<double>(dates, s_values, ResamplingFrequency.Monthly, ResamplingMethod.Max);
        var weekly = Resampler.Resample<double>(dates, s_values, ResamplingFrequency.Weekly, ResamplingMethod.Min);

        DateTime64[] months = [new(Utc(2024, 2, 1)), new(Utc(2024, 3, 1)), new(Utc(2025, 1, 1))];
        DateTime64[] weeks = [new(Utc(2024, 2, 25)), new(Utc(2024, 3, 3)), new(Utc(2024, 12, 29))];
        Assert.Equal(months, Periods<DateTime64>(monthly));
        Assert.Equal([2, 5, 6], Values<double>(monthly));
        Assert.Equal(weeks, Periods<DateTime64>(weekly));
        Assert.Equal([1, 3, 6], Values<double>(weekly));
    }

    [Fact]
    public void Resample_DateTime_GroupsByTheWallClockDate()
    {
        DateTime[] dates =
        [
            new(2024, 2, 28, 23, 59, 59, DateTimeKind.Local),
            new(2024, 2, 29, 0, 0, 0, DateTimeKind.Unspecified),
            new(2024, 2, 29, 12, 0, 0, DateTimeKind.Utc),
            new(2024, 3, 1, 0, 0, 0, DateTimeKind.Local),
        ];
        long[] values = [1, 2, 4, 8];

        var daily = Resampler.Resample<long>(dates, values, ResamplingFrequency.Daily, ResamplingMethod.Sum);
        var yearly = Resampler.Resample<long>(dates, values, ResamplingFrequency.Yearly, ResamplingMethod.Last);

        DateTime[] days = [new(2024, 2, 28), new(2024, 2, 29), new(2024, 3, 1)];
        Assert.Equal(days, Periods<DateTime>(daily));
        Assert.Equal([1L, 6L, 8L], Values<long>(daily));
        Assert.Equal([new DateTime(2024, 1, 1)], Periods<DateTime>(yearly));
        Assert.Equal([8L], Values<long>(yearly));
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0)
    {
        return new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.Zero);
    }

    private static T[] Periods<T>(ReadOnlyDataFrame frame)
        where T : IEquatable<T>
    {
        return frame.GetRequiredNamedSeriesWithElementType<T>(Resampler.PeriodSeriesName).AsReadOnlySpan().ToArray();
    }

    private static T[] Values<T>(ReadOnlyDataFrame frame)
        where T : IEquatable<T>
    {
        return frame.GetRequiredNamedSeriesWithElementType<T>(Resampler.ValueSeriesName).AsReadOnlySpan().ToArray();
    }
}
