// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>
/// Aggregates chronologically ordered observations into calendar periods.
/// Weekly periods start on Sunday. Periods without observations are omitted.
/// </summary>
public static class Resampler
{
    /// <summary>The series name assigned to the period column of the resampled data frame ("period").</summary>
    public const string PeriodSeriesName = "period";

    /// <summary>The series name assigned to the value column of the resampled data frame ("value").</summary>
    public const string ValueSeriesName = "value";

    /// <summary>
    /// Aggregates each UTC period of paired dates and values into one data frame row.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is unsupported, the spans differ in length, or dates are out of order.</exception>
    /// <exception cref="NotSupportedException">The frequency or method is not a named one.</exception>
    /// <returns>A new <see cref="ReadOnlyDataFrame"/> containing the resampled series, with a <c>"period"</c> series of type <see cref="ReadOnlySeries{DateTimeOffset}"/> and a <c>"value"</c> series of type <see cref="ReadOnlySeries{T}"/> for the resampled values.</returns>
    /// <remarks>
    /// Converts each input to UTC before grouping. Period starts have zero offset.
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
    /// Aggregates each UTC period of paired dates and values into one data frame row.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is unsupported, the spans differ in length, or dates are out of order.</exception>
    /// <exception cref="NotSupportedException">The frequency or method is not a named one.</exception>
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
    /// Aggregates each wall-clock period into one row, ignoring <see cref="DateTime.Kind"/>.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is unsupported, the spans differ in length, or dates are out of order.</exception>
    /// <exception cref="NotSupportedException">The frequency or method is not a named one.</exception>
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

        if (!Enum.IsDefined(frequency))
        {
            throw new NotSupportedException($"Unsupported frequency: {frequency}");
        }

        if (!Enum.IsDefined(method))
        {
            throw new NotSupportedException($"Unsupported method: {method}");
        }

        List<TDate> periods = [];
        List<TValue> resampledValues = [];

        var next = 0;
        var date = dates.IsEmpty ? default : toDto(dates[0]);
        var period = dates.IsEmpty ? default : GetPeriodStart(date, frequency);
        while (next < dates.Length)
        {
            var start = next;
            var periodStart = period;
            while (++next < dates.Length)
            {
                var previous = date;
                date = toDto(dates[next]);
                if (date < previous)
                {
                    throw new ArgumentException("Dates must be in chronological order.", nameof(dates));
                }

                period = GetPeriodStart(date, frequency);
                if (period != periodStart)
                {
                    break;
                }
            }

            var span = values[start..next];

            var result = method switch
            {
                ResamplingMethod.Mean => SpanPrimitives.Mean(span),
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
