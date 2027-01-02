// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

public sealed partial class TickFormat
{
    private readonly CalendarText? _calendar;

    private TickFormat(CalendarText calendar)
        : this(percent: false, -1)
    {
        _calendar = calendar;
    }

    private enum CalendarText
    {
        Year,
        MonthAndYear,
        Date,
        Time,
        DateAndTime,
    }

    /// <summary>Gets a format for a UTC axis that writes only the year, such as 2024.</summary>
    public static TickFormat Year { get; } = new(CalendarText.Year);

    /// <summary>Gets a format for a UTC axis that writes the month and the year, such as Feb 2024.</summary>
    public static TickFormat MonthAndYear { get; } = new(CalendarText.MonthAndYear);

    /// <summary>Gets a format for a UTC axis that writes the date, such as 1 Feb 2024.</summary>
    public static TickFormat Date { get; } = new(CalendarText.Date);

    /// <summary>Gets a format for a UTC axis that writes the time of day without the date, such as 09:30.</summary>
    /// <remarks>
    /// The clock has 24 hours. Every label has seconds, and as many decimal places of a second as needed, if any visible tick
    /// needs them.
    /// </remarks>
    public static TickFormat Time { get; } = new(CalendarText.Time);

    /// <summary>Gets a format for a UTC axis that writes the date and the time of day, such as 1 Feb 2024 09:30.</summary>
    /// <remarks>It writes the time as <see cref="Time"/> does.</remarks>
    public static TickFormat DateAndTime { get; } = new(CalendarText.DateAndTime);

    /// <summary>Gets whether the format writes instants rather than numbers.</summary>
    internal bool IsUtc => _calendar is not null;

    /// <summary>Gets what the caller can do when this format gives misleading labels.</summary>
    internal string Remedy => IsUtc
        ? "Use a tick format that writes more of the date and time, or choose other ticks."
        : "Use a tick format with more decimal places, or choose other ticks.";

    /// <summary>Says whether a reader can tell the instants of automatic ticks from their labels.</summary>
    internal bool IsClear(ImmutableArray<Tick> ticks) =>
        ticks.All(tick => IsExact(tick.Value))
        // Times more than a day apart can differ, such as 03:17 and 09:22, and still look as if they were on one day.
        && (_calendar != CalendarText.Time
            || (ticks[^1].Value - ticks[0].Value).CompareTo(ExactNumber.FromInteger(TimeSpan.TicksPerDay)) < 0);

    /// <summary>Returns the .NET pattern for some instants.</summary>
    /// <param name="dates">The visible instants in UTC.</param>
    internal string FindPattern(ImmutableArray<DateTime> dates) => _calendar switch
    {
        CalendarText.Year => "yyyy",
        CalendarText.MonthAndYear => "MMM yyyy",
        CalendarText.Date => "d MMM yyyy",
        _ => UtcTicks.ClockFormat(UtcTicks.FindUnit(dates), sameDay: _calendar == CalendarText.Time),
    };

    // A time leaves out the date by intention, so only the ticks together can show whether that misleads.
    private static bool IsExact(CalendarText calendar, ExactNumber value)
    {
        var date = UtcInstant.ToDateTime(value);
        return calendar switch
        {
            CalendarText.Year => date.TimeOfDay == TimeSpan.Zero && date.DayOfYear == 1,
            CalendarText.MonthAndYear => date.TimeOfDay == TimeSpan.Zero && date.Day == 1,
            CalendarText.Date => date.TimeOfDay == TimeSpan.Zero,
            _ => true,
        };
    }
}
