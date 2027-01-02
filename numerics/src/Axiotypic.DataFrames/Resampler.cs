// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// Aggregates chronologically ordered observations into calendar periods.
/// Weekly periods start on Sunday. Periods without observations are omitted, unless
/// <see cref="ResamplingOptions.EmptyPeriodHandling"/> says otherwise.
/// </summary>
/// <remarks>
/// When periods are omitted, the row before another can be from more than one period earlier. With values in January,
/// February and April, a lag of one row compares April with February. Ask for every period before you compare rows.
/// </remarks>
public static class Resampler
{
    /// <summary>The series name assigned to the period column of the resampled data frame ("period").</summary>
    public const string PeriodSeriesName = "period";

    /// <summary>The series name assigned to the value column of the resampled data frame ("value").</summary>
    public const string ValueSeriesName = "value";

    /// <summary>
    /// The series name assigned to the completeness column of the resampled data frame ("complete"). The frame has this
    /// column only when <see cref="ResamplingOptions.DataThrough"/> has a value.
    /// </summary>
    public const string CompleteSeriesName = "complete";

    internal static ResamplingOptions DefaultOptions { get; } = new();

    /// <summary>
    /// Aggregates each UTC period of paired dates and values into one data frame row.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is unsupported, the spans differ in length, or dates are out of order.</exception>
    /// <exception cref="NotSupportedException">The frequency or method is not a named one.</exception>
    /// <exception cref="OverflowException">A sum of integers or decimals overflows, also one for a mean, or reaches the
    /// value that marks NA.</exception>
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
        return Resample(dates, values, frequency, method, DefaultOptions);
    }

    /// <summary>
    /// Aggregates each UTC period of paired dates and values into one data frame row, with a choice of calendar.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <param name="options">The start of the year, what to do with empty periods, and how far the data runs.</param>
    /// <exception cref="ArgumentOutOfRangeException">The first month of the year is outside 1 to 12.</exception>
    /// <exception cref="NotSupportedException">The frequency, method or choice for empty periods is not a named one.</exception>
    /// <exception cref="OverflowException">A period has no observations, its value should be missing, and
    /// <typeparamref name="T"/> has no NaN or NA. Or a sum of integers or decimals overflows, also one for a mean, or
    /// reaches the value that marks NA.</exception>
    /// <returns>The frame that the overload without options gives, with a <see cref="CompleteSeriesName"/> series of type
    /// <see cref="ReadOnlySeries{Boolean}"/> as well if <see cref="ResamplingOptions.DataThrough"/> has a value.</returns>
    /// <inheritdoc cref="Resample{T}(ReadOnlySpan{DateTimeOffset}, ReadOnlySpan{T}, ResamplingFrequency, ResamplingMethod)"/>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTimeOffset> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method,
        ResamplingOptions options)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(options);

        return Resample(dates, values, static dto => dto.UtcTicks, static dto => dto, frequency, method, options);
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
    /// <exception cref="OverflowException">A sum of integers or decimals overflows, also one for a mean, or reaches the
    /// value that marks NA.</exception>
    /// <returns>A new <see cref="ReadOnlyDataFrame"/> containing the resampled series, with a <c>"period"</c> series of type <see cref="ReadOnlySeries{DateTime64}"/> and a <c>"value"</c> series of type <see cref="ReadOnlySeries{T}"/> for the resampled values.</returns>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTime64> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method)
        where T : struct, INumber<T>
    {
        return Resample(dates, values, frequency, method, DefaultOptions);
    }

    /// <summary>
    /// Aggregates each UTC period of paired dates and values into one data frame row, with a choice of calendar.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <param name="options">The start of the year, what to do with empty periods, and how far the data runs.</param>
    /// <exception cref="ArgumentOutOfRangeException">The first month of the year is outside 1 to 12.</exception>
    /// <exception cref="NotSupportedException">The frequency, method or choice for empty periods is not a named one.</exception>
    /// <exception cref="OverflowException">A period has no observations, its value should be missing, and
    /// <typeparamref name="T"/> has no NaN or NA. Or a sum of integers or decimals overflows, also one for a mean, or
    /// reaches the value that marks NA.</exception>
    /// <returns>The frame that the overload without options gives, with a <see cref="CompleteSeriesName"/> series of type
    /// <see cref="ReadOnlySeries{Boolean}"/> as well if <see cref="ResamplingOptions.DataThrough"/> has a value.</returns>
    /// <inheritdoc cref="Resample{T}(ReadOnlySpan{DateTime64}, ReadOnlySpan{T}, ResamplingFrequency, ResamplingMethod)"/>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTime64> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method,
        ResamplingOptions options)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(options);

        return Resample(
            dates,
            values,
            static date => date.ToDateTimeOffset().UtcTicks,
            DateTime64.FromDateTimeOffset,
            frequency,
            method,
            options);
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
    /// <exception cref="OverflowException">A sum of integers or decimals overflows, also one for a mean, or reaches the
    /// value that marks NA.</exception>
    /// <returns>A new <see cref="ReadOnlyDataFrame"/> containing the resampled series, with a <c>"period"</c> series of type <see cref="ReadOnlySeries{DateTime}"/> and a <c>"value"</c> series of type <see cref="ReadOnlySeries{T}"/> for the resampled values.</returns>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTime> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method)
        where T : struct, INumber<T>
    {
        return Resample(dates, values, frequency, method, DefaultOptions);
    }

    /// <summary>
    /// Aggregates each wall-clock period of paired dates and values into one data frame row, with a choice of calendar.
    /// </summary>
    /// <param name="dates">Dates in chronological order, one per value.</param>
    /// <param name="values">The values to resample, paired with dates by index.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <param name="options">The start of the year, what to do with empty periods, and how far the data runs.</param>
    /// <exception cref="ArgumentOutOfRangeException">The first month of the year is outside 1 to 12.</exception>
    /// <exception cref="NotSupportedException">The frequency, method or choice for empty periods is not a named one.</exception>
    /// <exception cref="OverflowException">A period has no observations, its value should be missing, and
    /// <typeparamref name="T"/> has no NaN or NA. Or a sum of integers or decimals overflows, also one for a mean, or
    /// reaches the value that marks NA.</exception>
    /// <returns>The frame that the overload without options gives, with a <see cref="CompleteSeriesName"/> series of type
    /// <see cref="ReadOnlySeries{Boolean}"/> as well if <see cref="ResamplingOptions.DataThrough"/> has a value.</returns>
    /// <inheritdoc cref="Resample{T}(ReadOnlySpan{DateTime}, ReadOnlySpan{T}, ResamplingFrequency, ResamplingMethod)"/>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateTime> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method,
        ResamplingOptions options)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(options);

        return Resample(dates, values, static dt => dt.Ticks, static dto => dto.Date, frequency, method, options);
    }

    /// <summary>Groups plain dates into calendar periods without a time zone.</summary>
    /// <returns>A frame with each period's first day as a <see cref="DateOnly"/> in <c>period</c> and its
    /// aggregate of type <typeparamref name="T"/> in <c>value</c>.</returns>
    /// <inheritdoc cref="Resample{T}(ReadOnlySpan{DateTimeOffset}, ReadOnlySpan{T}, ResamplingFrequency, ResamplingMethod)" path="/param|/exception"/>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateOnly> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method)
        where T : struct, INumber<T>
    {
        return Resample(dates, values, frequency, method, DefaultOptions);
    }

    /// <summary>Groups plain dates into calendar periods with the specified calendar and gap rules.</summary>
    /// <returns>The same columns as the overload without options, plus <c>complete</c> when
    /// <see cref="ResamplingOptions.DataThrough"/> has a value.</returns>
    /// <inheritdoc cref="Resample{T}(ReadOnlySpan{DateTimeOffset}, ReadOnlySpan{T}, ResamplingFrequency, ResamplingMethod, ResamplingOptions)" path="/param|/exception"/>
    public static ReadOnlyDataFrame Resample<T>(
        ReadOnlySpan<DateOnly> dates,
        ReadOnlySpan<T> values,
        ResamplingFrequency frequency,
        ResamplingMethod method,
        ResamplingOptions options)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(options);

        return Resample(dates, values, static day => day.DayNumber * TimeSpan.TicksPerDay,
            static start => DateOnly.FromDateTime(start.UtcDateTime), frequency, method, options);
    }

    private static ReadOnlyDataFrame Resample<TDate, TValue>(
        ReadOnlySpan<TDate> dates,
        ReadOnlySpan<TValue> values,
        Func<TDate, long> toTicks,
        Func<DateTimeOffset, TDate> fromDto,
        ResamplingFrequency frequency,
        ResamplingMethod method,
        ResamplingOptions options)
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

        ResamplingOptions.Validate(options);

        List<TDate> periods = [];
        List<TValue> resampledValues = [];
        List<bool>? complete = options.DataThrough is null ? null : [];
        TValue? missing = null;

        // The tick after the last day that the data covers. A period is complete if it ends by then.
        var dataEnd = options.DataThrough is { } day ? (day.DayNumber + 1) * TimeSpan.TicksPerDay : 0;
        var next = 0;
        var ticks = dates.IsEmpty ? 0 : toTicks(dates[0]);
        var nextPeriod = ticks;

        while (next < dates.Length)
        {
            var start = next;
            var period = GetPeriod(ticks, frequency, options.FirstMonthOfYear);
            AddEmptyPeriods(period.Start);

            while (++next < dates.Length)
            {
                var previous = ticks;
                ticks = toTicks(dates[next]);
                if (ticks < previous)
                {
                    throw new ArgumentException("Dates must be in chronological order.", nameof(dates));
                }

                if (ticks >= period.End)
                {
                    break;
                }
            }

            var span = values[start..next];

            Add(period, method switch
            {
                ResamplingMethod.Mean => Reduction.Mean<TValue, TValue>(span),
                ResamplingMethod.Min => ElementwiseKernels.Min(span),
                ResamplingMethod.Max => ElementwiseKernels.Max(span),
                ResamplingMethod.First => span[0],
                ResamplingMethod.Last => span[^1],
                // The kernel wraps integers around, so check them.
                ResamplingMethod.Sum when NumericsNumberHelper.IsIntegerType<TValue>() => Reduction.SumChecked<TValue, TValue>(span),
                ResamplingMethod.Sum => ElementwiseKernels.Sum(span),
                _ => throw new NotSupportedException($"Unsupported method: {method}"),
            });
        }

        if (!dates.IsEmpty)
        {
            AddEmptyPeriods(dataEnd);
        }

        var dateSeries = Series.Create(periods.ToArray(), PeriodSeriesName);
        var valueSeries = Series.Create(resampledValues.ToArray(), ValueSeriesName);

        return complete is null
            ? ReadOnlyDataFrame.Create([dateSeries, valueSeries])
            : ReadOnlyDataFrame.Create([dateSeries, valueSeries, Series.Create(complete.ToArray(), CompleteSeriesName)]);

        // Adds the periods that start before a time and after the last period added.
        void AddEmptyPeriods(long end)
        {
            while (options.EmptyPeriodHandling != EmptyPeriodHandling.Omit && nextPeriod < end)
            {
                var period = GetPeriod(nextPeriod, frequency, options.FirstMonthOfYear);

                // A type without a missing value throws at the first empty period, so later ones need no message.
                Add(period, options.EmptyPeriodHandling == EmptyPeriodHandling.Zero
                    ? TValue.Zero
                    : missing ??= NumericsNumberHelper.GetMissing<TValue>(
                        $"The period that starts on {DateOnly.FromDateTime(new DateTime(period.Start)):O}"));
            }
        }

        void Add((long Start, long End) period, TValue value)
        {
            periods.Add(fromDto(new DateTimeOffset(period.Start, TimeSpan.Zero)));
            resampledValues.Add(value);
            complete?.Add(period.End <= dataEnd);
            nextPeriod = period.End;
        }
    }

    /// <summary>Gets the ticks at which the period that holds a time starts, and at which the next one starts.</summary>
    /// <remarks>The last period can end after the last date that can be represented.</remarks>
    internal static (long Start, long End) GetPeriod(long ticks, ResamplingFrequency frequency, int firstMonthOfYear)
    {
        var day = new DateTime(ticks).Date;

        return frequency switch
        {
            ResamplingFrequency.Daily => (day.Ticks, day.Ticks + TimeSpan.TicksPerDay),
            ResamplingFrequency.Weekly => GetWeek(day),
            ResamplingFrequency.Monthly => GetMonths(day, 1, firstMonthOfYear),
            ResamplingFrequency.Quarterly => GetMonths(day, 3, firstMonthOfYear),
            ResamplingFrequency.Yearly => GetMonths(day, 12, firstMonthOfYear),
            _ => throw new NotSupportedException($"Unsupported frequency: {frequency}"),
        };
    }

    private static (long Start, long End) GetWeek(DateTime day)
    {
        var start = day.Ticks - ((int)day.DayOfWeek * TimeSpan.TicksPerDay);

        // The first week starts before the first date that can be represented.
        return (Math.Max(start, 0), start + (7 * TimeSpan.TicksPerDay));
    }

    private static (long Start, long End) GetMonths(DateTime day, int count, int firstMonthOfYear)
    {
        // Months are counted from January of the year 0. Adding a year keeps the remainder positive.
        var month = (day.Year * 12) + day.Month - 1;
        var start = month - ((month - (firstMonthOfYear - 1) + 12) % count);

        return (GetMonthTicks(start), GetMonthTicks(start + count));
    }

    /// <summary>Gets the ticks at which a month starts, or zero for a month in the year 0.</summary>
    private static long GetMonthTicks(int month)
    {
        const int MonthsInCycle = 400 * 12;
        const long TicksInCycle = 146_097 * TimeSpan.TicksPerDay;

        return month switch
        {
            < 12 => 0,

            // The last year or quarter can end after the last date. The calendar repeats every 400 years.
            >= 10_000 * 12 => GetMonthTicks(month - MonthsInCycle) + TicksInCycle,
            _ => new DateTime(month / 12, (month % 12) + 1, 1).Ticks,
        };
    }
}
