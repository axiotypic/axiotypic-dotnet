// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// Compares <see cref="Resampler"/> with the pandas results in <c>../Axiotypic.Numerics.Tests/ReferenceValues/resampling.json</c>.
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
        var exact = new double[periods.Length];
        var rounded = Array.ConvertAll(ReferenceFile.Doubles(expected.GetProperty("Magnitude")), m => m * Tolerance);

        foreach (var method in Enum.GetValues<ResamplingMethod>())
        {
            var results = ReferenceFile.Doubles(expected.GetProperty(method.ToString()));
            var tolerances = method is ResamplingMethod.Mean or ResamplingMethod.Sum ? rounded : exact;

            AssertFrame<DateTimeOffset, double>(
                utcPeriods, results, Resampler.Resample(offsetDates, values, frequency, method), tolerances);
            AssertFrame<DateTime64, double>(
                periods64, results, Resampler.Resample(dates64, values, frequency, method), tolerances);
            AssertFrame<DateTime, double>(
                periods, results, Resampler.Resample(dates, values, frequency, method), tolerances);
        }
    }

    [Theory]
    [InlineData(ResamplingFrequency.Daily)]
    [InlineData(ResamplingFrequency.Weekly)]
    [InlineData(ResamplingFrequency.Monthly)]
    [InlineData(ResamplingFrequency.Yearly)]
    [InlineData(ResamplingFrequency.Quarterly)]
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

        var exact = new double[periods.Length];

        // The mean of integers truncates here and not in pandas.
        foreach (var method in Enum.GetValues<ResamplingMethod>().Where(m => m != ResamplingMethod.Mean))
        {
            var results = ReferenceFile.Doubles(expected.GetProperty(method.ToString()));

            AssertFrame<DateTime64, int>(
                periods, results, Resampler.Resample(dates, integers, frequency, method), exact);
            AssertFrame<DateTime64, NaInt<int>>(
                periods, results, Resampler.Resample(dates, nullable, frequency, method), exact);
        }
    }

    [Theory]
    [InlineData("leap_year")]
    [InlineData("around_1970")]
    [InlineData("whole_numbers")]
    public void Resample_WithEveryPeriod_MatchesPandas(string name)
    {
        var entry = ReferenceFile.Find(s_observations, name);
        var dates = entry.GetProperty("unixMilliseconds").EnumerateArray()
            .Select(e => DateTimeOffset.FromUnixTimeMilliseconds(e.GetInt64())).ToArray();
        var values = ReferenceFile.Doubles(entry.GetProperty("values"));
        var ones = Array.ConvertAll(values, _ => 1);

        foreach (var expected in entry.GetProperty("completeCalendars").EnumerateArray())
        {
            var frequency = Enum.Parse<ResamplingFrequency>(expected.GetProperty("frequency").GetString()!);
            var options = new ResamplingOptions
            {
                EmptyPeriodHandling = EmptyPeriodHandling.Missing,
                FirstMonthOfYear = expected.GetProperty("firstMonthOfYear").GetInt32(),
            };
            DateTimeOffset[] periods =
            [
                .. expected.GetProperty("period").EnumerateArray()
                    .Select(e => new DateTimeOffset(e.GetDateTime(), TimeSpan.Zero)),
            ];
            double[] largest =
            [
                .. expected.GetProperty("max").EnumerateArray()
                    .Select(e => e.ValueKind == JsonValueKind.Null ? double.NaN : e.GetDouble()),
            ];
            var exact = new double[periods.Length];

            AssertFrame<DateTimeOffset, double>(
                periods, largest, Resampler.Resample(dates, values, frequency, ResamplingMethod.Max, options), exact);

            // Adding up ones counts the observations, and an empty period has none.
            AssertFrame<DateTimeOffset, int>(
                periods,
                ReferenceFile.Doubles(expected.GetProperty("count")),
                Resampler.Resample(
                    dates, ones, frequency, ResamplingMethod.Sum, options with { EmptyPeriodHandling = EmptyPeriodHandling.Zero }),
                exact);
        }
    }

    private static void AssertFrame<TDate, TValue>(
        TDate[] periods,
        double[] expected,
        ReadOnlyDataFrame frame,
        double[] tolerances)
        where TDate : IEquatable<TDate>
        where TValue : struct, INumber<TValue>
    {
        Assert.Equal(periods, Assert.IsType<ReadOnlySeries<TDate>>(frame[Resampler.PeriodSeriesName]).ToArray());

        var series = Assert.IsType<ReadOnlySeries<TValue>>(frame[Resampler.ValueSeriesName]);
        var actual = Array.ConvertAll(series.ToArray(), double.CreateChecked);

        Assert.Equal(expected.Length, actual.Length);

        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerances[i]);
        }
    }
}
