// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// Time-series resampling utilities. <see cref="Resample{T}(ReadOnlySpan{DateTimeOffset}, ReadOnlySpan{T}, ResamplingFrequency, ResamplingMethod)"/>
/// and friends bin a sequence of timestamped values to a coarser
/// <see cref="ResamplingFrequency"/> using a chosen aggregation
/// <see cref="ResamplingMethod"/>.
/// </summary>
public static class Resampler
{
    /// <summary>The series name assigned to the period column of the resampled data frame ("period").</summary>
    public const string PeriodSeriesName = "period";

    /// <summary>The series name assigned to the value column of the resampled data frame ("value").</summary>
    public const string ValueSeriesName = "value";

    /// <summary>
    /// Resamples the specified series in the data frame to a new frequency using the specified method.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a type a series can hold, such as <see cref="decimal"/>.</exception>
    /// <returns>A new <see cref="ReadOnlyDataFrame"/> containing the resampled series, with a <c>"period"</c> series of type <see cref="ReadOnlySeries{DateTimeOffset}"/> and a <c>"value"</c> series of type <see cref="ReadOnlySeries{T}"/> for the resampled values.</returns>
    /// <remarks>
    /// Periods are UTC calendar periods with zero offset. Each input is converted to UTC before bucketing;
    /// this does not group by the caller's local day. The DateTime overload instead uses wall-clock dates.
    /// </remarks>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTimeOffset> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method)
        where T : struct, INumber<T>
    {
        return Resample(dates, values, static dto => dto, static dto => dto, frequency, method);
    }

    /// <summary>
    /// Resamples the specified series in the data frame to a new frequency using the specified method.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a type a series can hold, such as <see cref="decimal"/>.</exception>
    /// <returns>A new <see cref="ReadOnlyDataFrame"/> containing the resampled series, with a <c>"period"</c> series of type <see cref="ReadOnlySeries{DateTime64}"/> and a <c>"value"</c> series of type <see cref="ReadOnlySeries{T}"/> for the resampled values.</returns>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTime64> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method)
        where T : struct, INumber<T>
    {
        return Resample(dates, values, static dto => dto, static dto => dto, frequency, method);
    }

    /// <summary>
    /// Resamples the specified series in the data frame to a new frequency using the specified method.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a type a series can hold, such as <see cref="decimal"/>.</exception>
    /// <returns>A new <see cref="ReadOnlyDataFrame"/> containing the resampled series, with a <c>"period"</c> series of type <see cref="ReadOnlySeries{DateTime}"/> and a <c>"value"</c> series of type <see cref="ReadOnlySeries{T}"/> for the resampled values.</returns>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTime> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method)
        where T : struct, INumber<T>
    {
        return Resample(dates, values, static dt => new DateTimeOffset(dt.Ticks, TimeSpan.Zero), static dto => dto.Date, frequency, method);
    }

    private static ReadOnlyDataFrame Resample<TDate, TValue>(
        ReadOnlySpan<TDate> dates,
        ReadOnlySpan<TValue> values,
        Func<TDate, DateTimeOffset> toDto,
        Func<DateTimeOffset, TDate> fromDto,
        ResamplingFrequency frequency,
        ResamplingMethod method)
        where TValue : struct, INumber<TValue>
        where TDate : IEquatable<TDate>
    {
        // The result is a series of TValue, and a series holds only the tagged element types.
        _ = Series.GetDataType<TValue>();

        if (dates.Length != values.Length)
        {
            throw new ArgumentException($"`{nameof(dates)}` and `{nameof(values)}` must have the same length.");
        }

        var idx = 0;
        var n = dates.Length;

        List<TDate> periods = [];
        List<TValue> resampledValues = [];

        while (idx < n)
        {
            // Determine the start of the current resampling period
            var periodStart = GetPeriodStart(toDto(dates[idx]), frequency);

            // Find the end of this period
            var start = idx;
            idx++;
            while (idx < n && GetPeriodStart(toDto(dates[idx]), frequency) == periodStart)
            {
                idx++;
            }

            var length = idx - start;
            var span = values.Slice(start, length);

            var result = method switch
            {
                ResamplingMethod.Mean => TensorPrimitives.Average(span),
                ResamplingMethod.Min => TensorPrimitives.Min(span),
                ResamplingMethod.Max => TensorPrimitives.Max(span),
                ResamplingMethod.First => span[0],
                ResamplingMethod.Last => span[^1],
                ResamplingMethod.Sum => TensorPrimitives.Sum(span),
                _ => throw new NotSupportedException($"Unsupported method: {method}"),
            };

            periods.Add(fromDto(periodStart));
            resampledValues.Add(result);
        }

        var dateSeries = Series.Create(periods.ToArray(), PeriodSeriesName);
        var valueSeries = Series.Create(resampledValues.ToArray(), ValueSeriesName);

        return ReadOnlyDataFrame.Create([dateSeries, valueSeries]);
    }

    private static DateTimeOffset GetPeriodStart(DateTimeOffset date, ResamplingFrequency frequency)
    {
        var utc = date.ToUniversalTime();

        return frequency switch
        {
            ResamplingFrequency.Daily => new DateTimeOffset(utc.Year, utc.Month, utc.Day, 0, 0, 0, TimeSpan.Zero),
            ResamplingFrequency.Weekly => GetWeeklyPeriodStart(utc),
            ResamplingFrequency.Monthly => new DateTimeOffset(utc.Year, utc.Month, 1, 0, 0, 0, TimeSpan.Zero),
            ResamplingFrequency.Yearly => new DateTimeOffset(utc.Year, 1, 1, 0, 0, 0, TimeSpan.Zero),
            _ => throw new NotSupportedException($"Unsupported frequency: {frequency}"),
        };
    }

    private static DateTimeOffset GetWeeklyPeriodStart(DateTimeOffset utc)
    {
        var dayStart = new DateTimeOffset(utc.Year, utc.Month, utc.Day, 0, 0, 0, TimeSpan.Zero);
        var daysToSubtract = (int)utc.DayOfWeek;
        return dayStart.Ticks < TimeSpan.TicksPerDay * daysToSubtract
            ? DateTimeOffset.MinValue
            : dayStart.AddDays(-daysToSubtract);
    }
}
