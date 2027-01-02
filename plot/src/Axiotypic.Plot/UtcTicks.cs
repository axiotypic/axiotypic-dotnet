// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>Labels chosen instants and places automatic ticks at Gregorian calendar boundaries in UTC.</summary>
internal static class UtcTicks
{
    private static readonly int[] _months = [1, 2, 3, 6, 12, 24, 60, 120, 240, 600, 1200, 2400, 6000, 12000, 24000, 60000];
    private static readonly long[] _steps = Steps();

    /// <summary>Offers whole months and years, then shorter steps, each from fine to coarse. No step generates more than the requested number of intervals.</summary>
    /// <remarks>A format changes the labels and not the choices, so it can make a label misleading.</remarks>
    public static IEnumerable<ImmutableArray<Tick>> Choices(
        PreparedDomain domain, int intervals, CultureInfo culture, TickFormat? format = null)
    {
        // A margin can put a limit between two instants. Use the first and last instants inside the limits.
        var start = new DateTime((long)domain.Start.Ceiling(), DateTimeKind.Utc);
        var end = new DateTime((long)domain.End.Floor(), DateTimeKind.Utc);
        var span = end.Ticks - start.Ticks;
        if (span >= 28 * TimeSpan.TicksPerDay)
        {
            var firstMonth = (start.Year * 12) + start.Month - 1;
            if (start.Day != 1 || start.TimeOfDay != TimeSpan.Zero)
            {
                firstMonth++;
            }

            var lastMonth = (end.Year * 12) + end.Month - 1;
            foreach (var months in _months)
            {
                var first = (firstMonth + months - 1) / months;
                var count = (lastMonth / months) - first + 1;
                if (count is >= 2 && count <= intervals + 1)
                {
                    var dates = Enumerable.Range(first, count).Select(i =>
                        new DateTime(i * months / 12, (i * months % 12) + 1, 1, 0, 0, 0, DateTimeKind.Utc)).ToImmutableArray();
                    yield return Make(dates, months >= 12 ? "yyyy" : "MMM yyyy");
                }
            }
        }

        // Align to midnight, or to a Monday for whole weeks. Work in indices so no step past year 9999 is needed.
        foreach (var step in _steps)
        {
            var first = (start.Ticks + step - 1) / step;
            var count = (end.Ticks / step) - first + 1;
            if (count < 2 || count > intervals + 1)
            {
                continue;
            }

            var dates = Enumerable.Range(0, (int)count).Select(i => new DateTime((first + i) * step, DateTimeKind.Utc)).ToImmutableArray();
            yield return Make(dates, step >= TimeSpan.TicksPerDay ? "d MMM yyyy" : ClockFormat(step, start.Date == end.Date));
        }

        // Very short or awkwardly aligned domains can have no pair of interior boundaries.
        yield return Make([start, end], start.TimeOfDay == TimeSpan.Zero && end.TimeOfDay == TimeSpan.Zero
            ? "d MMM yyyy"
            : ClockFormat(1, start.Date == end.Date));

        ImmutableArray<Tick> Make(ImmutableArray<DateTime> dates, string pattern)
        {
            var labels = format is null ? Labels(dates, pattern, culture) : Labels(dates, format, culture);
            var width = domain.End - domain.Start;
            return ImmutableArray.CreateRange(dates.Select((date, i) =>
            {
                var value = ExactNumber.FromInteger(date.Ticks);
                return new Tick(value, value.ToShare(domain.Start, width), labels[i]);
            }));
        }
    }

    /// <summary>Names every visible requested instant without moving it to a calendar boundary.</summary>
    public static ImmutableArray<Tick> Label(
        ImmutableArray<TickPosition> positions, PreparedDomain domain, CultureInfo culture, TickFormat? format)
    {
        if (positions.IsEmpty)
        {
            return [];
        }

        var dates = ImmutableArray.CreateRange(positions, tick => UtcInstant.ToDateTime(tick.Value));
        var labels = format is null ? Labels(dates, Pattern(dates, domain), culture) : Labels(dates, format, culture);
        return ImmutableArray.CreateRange(positions.Select((position, i) => new Tick(position.Value, position.Fraction, labels[i])));
    }

    private static string Pattern(ImmutableArray<DateTime> dates, PreparedDomain domain)
    {
        if (dates.All(date => date.TimeOfDay == TimeSpan.Zero))
        {
            if (dates.Length > 1 && dates.All(date => date.Day == 1))
            {
                return dates.All(date => date.Month == 1) ? "yyyy" : "MMM yyyy";
            }

            return "d MMM yyyy";
        }

        var firstDay = (long)domain.Start.Ceiling() / TimeSpan.TicksPerDay;
        var lastDay = (long)domain.End.Floor() / TimeSpan.TicksPerDay;
        return ClockFormat(FindUnit(dates), firstDay == lastDay);
    }

    /// <summary>Finds the precision that represents the time of every instant, from a minute down to 100 ns.</summary>
    public static long FindUnit(ImmutableArray<DateTime> dates)
    {
        var unit = TimeSpan.TicksPerMinute;
        foreach (var date in dates)
        {
            while (date.Ticks % unit != 0)
            {
                unit = unit == TimeSpan.TicksPerMinute ? TimeSpan.TicksPerSecond : unit / 10;
            }
        }

        return unit;
    }

    /// <summary>Returns the .NET pattern of a clock with this precision. It includes the date unless one day holds the whole axis.</summary>
    public static string ClockFormat(long step, bool sameDay)
    {
        var pattern = sameDay ? "HH:mm" : "d MMM yyyy HH:mm";
        if (step < TimeSpan.TicksPerMinute)
        {
            pattern += ":ss";
        }

        if (step < TimeSpan.TicksPerSecond)
        {
            var digits = 7;
            while (step % 10 == 0)
            {
                digits--;
                step /= 10;
            }

            pattern += "." + new string('f', digits);
        }

        return pattern;
    }

    private static ImmutableArray<string> Labels(ImmutableArray<DateTime> dates, string pattern, CultureInfo culture)
    {
        var labels = Write(dates, pattern, culture);
        // A culture can give several months the same abbreviation.
        return labels.Distinct(StringComparer.Ordinal).Count() == dates.Length
            ? labels
            : ImmutableArray.CreateRange(dates, date => date.ToString("O", CultureInfo.InvariantCulture));
    }

    /// <summary>Writes the labels of a format. If the culture makes more of them alike than the format does, all of them are invariant.</summary>
    private static ImmutableArray<string> Labels(ImmutableArray<DateTime> dates, TickFormat format, CultureInfo culture)
    {
        var pattern = format.FindPattern(dates);
        var localized = Write(dates, pattern, culture);
        if (Count(localized) == dates.Length)
        {
            return localized;
        }

        var invariant = Write(dates, pattern, CultureInfo.InvariantCulture);
        return Count(localized) < Count(invariant) ? invariant : localized;

        static int Count(ImmutableArray<string> labels) => labels.Distinct(StringComparer.Ordinal).Count();
    }

    // The boundaries are Gregorian even when the display culture uses a different calendar or date range.
    private static ImmutableArray<string> Write(ImmutableArray<DateTime> dates, string pattern, CultureInfo culture)
    {
        var format = culture.DateTimeFormat.Calendar is GregorianCalendar ? culture : CultureInfo.InvariantCulture;
        return ImmutableArray.CreateRange(dates, date => date.ToString(pattern, format));
    }

    private static long[] Steps()
    {
        var steps = new List<long>();
        for (long unit = 1; unit < TimeSpan.TicksPerSecond; unit *= 10)
        {
            steps.AddRange([unit, 2 * unit, 5 * unit]);
        }

        foreach (var unit in new[] { TimeSpan.TicksPerSecond, TimeSpan.TicksPerMinute })
        {
            steps.AddRange([unit, 2 * unit, 5 * unit, 10 * unit, 15 * unit, 30 * unit]);
        }

        const long hour = TimeSpan.TicksPerHour;
        const long day = TimeSpan.TicksPerDay;
        steps.AddRange([hour, 2 * hour, 3 * hour, 6 * hour, 12 * hour, day, 2 * day, 7 * day, 14 * day]);
        return [.. steps];
    }
}
