// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Numerics;

/// <summary>
/// Compares <see cref="Resampler"/> with the pandas results in <c>ReferenceValues/resampling.json</c>.
/// </summary>
public sealed class ResamplingReferenceTests
{
    // Relative to the sum of the magnitudes in the period, because positive and negative values can cancel.
    private const double Tolerance = 1e-14;

    private static readonly JsonElement s_observations =
        ReferenceFile.Load("resampling.json").GetProperty("observations");

    public static TheoryData<string, ResamplingFrequency> Cases
    {
        get
        {
            var cases = new TheoryData<string, ResamplingFrequency>();

            foreach (var name in s_observations.EnumerateArray().Select(e => e.GetProperty("name").GetString()!))
            {
                foreach (var frequency in Enum.GetValues<ResamplingFrequency>())
                {
                    cases.Add(name, frequency);
                }
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Resample_MatchesPandas(string name, ResamplingFrequency frequency)
    {
        var entry = ReferenceFile.Find(s_observations, name);
        var milliseconds = entry.GetProperty("unixMilliseconds").EnumerateArray().Select(e => e.GetInt64()).ToArray();
        var values = ReferenceFile.Doubles(entry.GetProperty("values"));
        var expected = entry.GetProperty("results").GetProperty(frequency.ToString());
        DateTime[] periods = [.. expected.GetProperty("Period").EnumerateArray().Select(e => e.GetDateTime())];

        // The offsets differ from value to value, and the instants do not.
        var offsetDates = milliseconds
            .Select((m, i) => DateTimeOffset.FromUnixTimeMilliseconds(m).ToOffset(TimeSpan.FromHours((i % 25) - 11)))
            .ToArray();
        var dates = Array.ConvertAll(offsetDates, d => d.UtcDateTime);
        var dates64 = Array.ConvertAll(milliseconds, m => new DateTime64(m));
        var utcPeriods = Array.ConvertAll(periods, p => new DateTimeOffset(p, TimeSpan.Zero));
        var periods64 = Array.ConvertAll(utcPeriods, p => new DateTime64(p));
        var largest = values.Sum(Math.Abs);

        foreach (var method in Enum.GetValues<ResamplingMethod>())
        {
            var results = ReferenceFile.Doubles(expected.GetProperty(method.ToString()));
            var tolerance = method is ResamplingMethod.Mean or ResamplingMethod.Sum ? Tolerance * largest : 0.0;

            AssertFrame(utcPeriods, results, Resampler.Resample(offsetDates, values, frequency, method), tolerance);
            AssertFrame(periods64, results, Resampler.Resample(dates64, values, frequency, method), tolerance);
            AssertFrame(periods, results, Resampler.Resample(dates, values, frequency, method), tolerance);
        }
    }

    [Theory]
    [InlineData(ResamplingFrequency.Daily)]
    [InlineData(ResamplingFrequency.Weekly)]
    [InlineData(ResamplingFrequency.Monthly)]
    [InlineData(ResamplingFrequency.Yearly)]
    public void Resample_OfWholeNumbers_MatchesPandas(ResamplingFrequency frequency)
    {
        var entry = ReferenceFile.Find(s_observations, "whole_numbers");
        var dates = entry.GetProperty("unixMilliseconds").EnumerateArray()
            .Select(e => new DateTime64(e.GetInt64())).ToArray();
        var integers = Array.ConvertAll(ReferenceFile.Doubles(entry.GetProperty("values")), v => (int)v);
        var nullable = Array.ConvertAll(integers, v => (NaInt<int>)v);
        var expected = entry.GetProperty("results").GetProperty(frequency.ToString());
        DateTime64[] periods =
        [
            .. expected.GetProperty("Period").EnumerateArray()
                .Select(e => new DateTime64(new DateTimeOffset(e.GetDateTime(), TimeSpan.Zero))),
        ];

        // The mean of integers truncates here and not in pandas.
        foreach (var method in Enum.GetValues<ResamplingMethod>().Where(m => m != ResamplingMethod.Mean))
        {
            var results = ReferenceFile.Doubles(expected.GetProperty(method.ToString()));

            AssertFrame(periods, results, Resampler.Resample(dates, integers, frequency, method), 0.0);
            AssertFrame(periods, results, Resampler.Resample(dates, nullable, frequency, method), 0.0);
        }
    }

    private static void AssertFrame<TDate>(
        TDate[] periods,
        double[] expected,
        ReadOnlyDataFrame frame,
        double tolerance)
        where TDate : IEquatable<TDate>
    {
        Assert.Equal(periods, Assert.IsType<ReadOnlySeries<TDate>>(frame[Resampler.PeriodSeriesName]).ToArray());

        var actual = frame[Resampler.ValueSeriesName] switch
        {
            ReadOnlySeries<double> series => series.ToArray(),
            ReadOnlySeries<int> series => ToDoubles(series),
            ReadOnlySeries<NaInt<int>> series => ToDoubles(series),
            var other => throw new InvalidOperationException($"Unexpected series: {other?.GetType()}"),
        };

        Assert.Equal(expected.Length, actual.Length);

        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance);
        }
    }

    private static double[] ToDoubles<T>(ReadOnlySeries<T> series)
        where T : struct, INumber<T>
    {
        return Array.ConvertAll(series.ToArray(), double.CreateChecked);
    }
}
