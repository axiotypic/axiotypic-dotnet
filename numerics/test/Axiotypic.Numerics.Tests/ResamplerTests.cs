// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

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
        Assert.Equal(1, sample![0]); // Mean of 1 and 2
        Assert.Equal(new DateTimeOffset(2023, 10, 2, 0, 0, 0, TimeSpan.Zero), period![1]);
        Assert.Equal(3, sample![1]); // Mean of 3 and 4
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
}
