// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Rows that follow each other in time, with exactly one row for each calendar period.</summary>
/// <remarks>
/// <c>Create</c> checks the rows, so any method that takes this object knows
/// that neighboring rows are neighboring periods. The periods are those of <see cref="Resampler"/>, with years that
/// start in January. A date can lie anywhere in its period. For quarters and years that start in another month, give the
/// first day of each.
/// <para>A <see cref="DateTimeOffset"/> counts by the date as written, in its own offset. <see cref="Resampler"/> counts it
/// in UTC, where local midnight on the first of a month can be in the month before. A <see cref="DateTime64"/> keeps no
/// offset, so it counts in UTC. If it came from local dates, a missing month can go unseen or a complete series can be
/// refused. Give local dates as one of the other types.</para>
/// </remarks>
public sealed class PeriodSequence
{
    private PeriodSequence(int count, ResamplingFrequency frequency) => (Count, Frequency) = (count, frequency);

    /// <summary>Gets the number of rows, which is also the number of periods.</summary>
    public int Count { get; }

    /// <summary>Gets the length of a period.</summary>
    public ResamplingFrequency Frequency { get; }

    /// <summary>Checks that each date, as written in its own offset, is in the period after the one before.</summary>
    /// <param name="dates">One date for each row, in the order of the rows.</param>
    /// <param name="frequency">The length of a period.</param>
    /// <exception cref="ArgumentException">There are no dates, or a date is in an earlier period than the one before, in
    /// the same period, or more than one period later. The message names the row.</exception>
    /// <exception cref="NotSupportedException">The frequency is not a named one.</exception>
    public static PeriodSequence Create(
        ReadOnlySpan<DateTimeOffset> dates, ResamplingFrequency frequency) =>
        Create(dates, static date => date.Ticks, frequency);

    /// <summary>Checks that each date is in the UTC period after the one before.</summary>
    /// <inheritdoc cref="Create(ReadOnlySpan{DateTimeOffset}, ResamplingFrequency)"/>
    public static PeriodSequence Create(
        ReadOnlySpan<DateTime64> dates, ResamplingFrequency frequency) =>
        Create(dates, static date => date.ToDateTimeOffset().UtcTicks, frequency);

    /// <summary>
    /// Checks that each date is in the wall-clock period after the one before, ignoring <see cref="DateTime.Kind"/>.
    /// </summary>
    /// <inheritdoc cref="Create(ReadOnlySpan{DateTimeOffset}, ResamplingFrequency)"/>
    public static PeriodSequence Create(
        ReadOnlySpan<DateTime> dates, ResamplingFrequency frequency) =>
        Create(dates, static date => date.Ticks, frequency);

    private static PeriodSequence Create<TDate>(
        ReadOnlySpan<TDate> dates, Func<TDate, long> toTicks, ResamplingFrequency frequency)
    {
        if (!Enum.IsDefined(frequency))
        {
            throw new NotSupportedException($"Unsupported frequency: {frequency}");
        }

        if (dates.IsEmpty)
        {
            throw new ArgumentException("There are no dates.", nameof(dates));
        }

        var previous = Resampler.GetPeriod(toTicks(dates[0]), frequency, 1);
        for (var i = 1; i < dates.Length; i++)
        {
            var period = Resampler.GetPeriod(toTicks(dates[i]), frequency, 1);
            if (period.Start != previous.End)
            {
                var problem = period.Start < previous.Start ? "is out of order"
                    : period.Start == previous.Start ? "repeats a period"
                    : "skips a period";
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Row {i} {problem}. Its period starts on {Day(period.Start)}, and that of row {i - 1} starts on {Day(previous.Start)}."),
                    nameof(dates));
            }

            previous = period;
        }

        return new PeriodSequence(dates.Length, frequency);

        static string Day(long ticks) => DateOnly.FromDateTime(new DateTime(ticks)).ToString("O", CultureInfo.InvariantCulture);
    }
}
