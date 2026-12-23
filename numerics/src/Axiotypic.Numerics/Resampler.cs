// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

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
    /// <exception cref="OverflowException">A sum of decimals or the sum for an integer mean overflows, or a sum reaches
    /// the value that marks NA.</exception>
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
        return Resample(dates, values, static dto => dto.UtcTicks, static dto => dto, frequency, method);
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
    /// <exception cref="OverflowException">A sum of decimals or the sum for an integer mean overflows, or a sum reaches
    /// the value that marks NA.</exception>
    /// <returns>A new <see cref="ReadOnlyDataFrame"/> containing the resampled series, with a <c>"period"</c> series of type <see cref="ReadOnlySeries{DateTime64}"/> and a <c>"value"</c> series of type <see cref="ReadOnlySeries{T}"/> for the resampled values.</returns>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTime64> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method)
        where T : struct, INumber<T>
    {
        return Resample(
            dates, values, static date => date.ToDateTimeOffset().UtcTicks, DateTime64.FromDateTimeOffset, frequency, method);
    }

    /// <summary>
    /// Aggregates each wall-clock period into one row, ignoring <see cref="DateTime.Kind"/>. The period starts have
    /// <see cref="DateTimeKind.Unspecified"/>.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is unsupported, the spans differ in length, or dates are out of order.</exception>
    /// <exception cref="NotSupportedException">The frequency or method is not a named one.</exception>
    /// <exception cref="OverflowException">A sum of decimals or the sum for an integer mean overflows, or a sum reaches
    /// the value that marks NA.</exception>
    /// <returns>A new <see cref="ReadOnlyDataFrame"/> containing the resampled series, with a <c>"period"</c> series of type <see cref="ReadOnlySeries{DateTime}"/> and a <c>"value"</c> series of type <see cref="ReadOnlySeries{T}"/> for the resampled values.</returns>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTime> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method)
        where T : struct, INumber<T>
    {
        return Resample(dates, values, static dt => dt.Ticks, static dto => dto.Date, frequency, method);
    }

    private static ReadOnlyDataFrame Resample<TDate, TValue>(
        ReadOnlySpan<TDate> dates,
        ReadOnlySpan<TValue> values,
        Func<TDate, long> toTicks,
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
        var ticks = dates.IsEmpty ? 0 : toTicks(dates[0]);
        while (next < dates.Length)
        {
            var start = next;
            var (periodStart, periodEnd) = GetPeriod(ticks, frequency);
            while (++next < dates.Length)
            {
                var previous = ticks;
                ticks = toTicks(dates[next]);
                if (ticks < previous)
                {
                    throw new ArgumentException("Dates must be in chronological order.", nameof(dates));
                }

                if (ticks >= periodEnd)
                {
                    break;
                }
            }

            var span = values[start..next];

            var result = method switch
            {
                ResamplingMethod.Mean => SpanPrimitives.Mean(span),
                ResamplingMethod.Min => ElementwiseKernels.Min(span),
                ResamplingMethod.Max => ElementwiseKernels.Max(span),
                ResamplingMethod.First => span[0],
                ResamplingMethod.Last => span[^1],
                ResamplingMethod.Sum => ElementwiseKernels.Sum(span),
                _ => throw new NotSupportedException($"Unsupported method: {method}"),
            };

            periods.Add(fromDto(periodStart));
            resampledValues.Add(result);
        }

        var dateSeries = Series.Create(periods.ToArray(), PeriodSeriesName);
        var valueSeries = Series.Create(resampledValues.ToArray(), ValueSeriesName);

        return ReadOnlyDataFrame.Create([dateSeries, valueSeries]);
    }

    /// <summary>Gets the start of the period that holds a time, and the ticks at which the next period starts.</summary>
    /// <remarks>The end is in ticks because the last period ends after the last date that can be represented.</remarks>
    private static (DateTimeOffset Start, long End) GetPeriod(long ticks, ResamplingFrequency frequency)
    {
        var day = new DateTime(ticks).Date;
        var (start, days) = frequency switch
        {
            ResamplingFrequency.Daily => (day.Ticks, 1),
            ResamplingFrequency.Weekly => (day.Ticks - ((int)day.DayOfWeek * TimeSpan.TicksPerDay), 7),
            ResamplingFrequency.Monthly =>
                (new DateTime(day.Year, day.Month, 1).Ticks, DateTime.DaysInMonth(day.Year, day.Month)),
            ResamplingFrequency.Yearly =>
                (new DateTime(day.Year, 1, 1).Ticks, DateTime.IsLeapYear(day.Year) ? 366 : 365),
            _ => throw new NotSupportedException($"Unsupported frequency: {frequency}"),
        };

        // The first week starts before the first date that can be represented.
        return (new DateTimeOffset(Math.Max(start, 0), TimeSpan.Zero), start + (days * TimeSpan.TicksPerDay));
    }
}
