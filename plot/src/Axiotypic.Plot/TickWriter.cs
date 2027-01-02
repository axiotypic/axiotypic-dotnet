// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Lists the ticks that an axis can have and writes their labels for the reader.</summary>
/// <param name="text">Gives the culture and the signs.</param>
internal sealed class TickWriter(TextMeasurer text)
{
    /// <summary>The most intervals that an axis gets automatically.</summary>
    public const int MaxIntervals = 10;

    /// <summary>Lists the choices of automatic ticks that need little room, from few ticks to many.</summary>
    public IEnumerable<ImmutableArray<Tick>> ListSparse(PreparedDomain domain, PreparedScale scale)
    {
        if (scale.Kind == ScaleKind.Utc)
        {
            ImmutableArray<ImmutableArray<Tick>> clear = [.. ListUtc(domain, MaxIntervals, scale.TickFormat)];

            if (!clear.IsEmpty || scale.TickFormat is not { } calendar)
            {
                return clear.Reverse();
            }

            // Every choice misleads. Prefer those that repeat a label, because the two ends alone can have different labels and hide
            // it. Times of day always have such a choice: the axis is then at least a day long, and the ticks of any step from 12 hours
            // up repeat a time. If no choice repeats a label, each has a tick whose date is cut short.
            ImmutableArray<ImmutableArray<Tick>> all = [.. UtcTicks.Choices(domain, MaxIntervals, text.Culture, calendar).Reverse()];
            var repeating = all.Where(ticks => FindRepeatedLabel(ticks) is not null).ToArray();
            return repeating.Length > 0 ? repeating : all;
        }

        if (scale.TickFormat is { } format && ListExact(domain, scale, format) is { IsEmpty: false } exact)
        {
            return exact.Reverse();
        }

        // If the format rounds a tick of every choice, keep them all. FindMisleadingLabel then finds one of those ticks.
        return Ticks.ListSparse(domain, scale.Kind, scale.WholeNumbers).Select(ticks => Write(ticks, scale));
    }

    /// <summary>Lists the choices of automatic ticks on a UTC axis that do not mislead a reader, in the order that layout tries them.</summary>
    public IEnumerable<ImmutableArray<Tick>> ListUtc(PreparedDomain domain, int intervals, TickFormat? format) =>
        UtcTicks.Choices(domain, intervals, text.Culture, format).Where(ticks => format?.IsClear(ticks) != false);

    /// <summary>Lists the choices of automatic ticks on a numeric axis whose labels a format does not round, from many ticks to few.</summary>
    // Rounded labels on evenly spaced ticks look uneven, such as 0, 3, 5 and 8 for steps of 2.5.
    public ImmutableArray<ImmutableArray<Tick>> ListExact(PreparedDomain domain, PreparedScale scale, TickFormat format) =>
        [.. Ticks.ListExact(domain, MaxIntervals, scale.Kind, scale.WholeNumbers, format.IsExact).Select(ticks => Write(ticks, scale))];

    /// <summary>Lists every choice of ticks on a numeric axis, from many ticks to few. The result is never empty.</summary>
    /// <remarks>Ticks that the caller asked for are the only choice.</remarks>
    public ImmutableArray<ImmutableArray<Tick>> ListAll(PreparedScale scale)
    {
        if (scale.Domain is not { } domain)
        {
            return [[]];
        }

        if (Requested(scale, domain) is { } requested)
        {
            return [requested];
        }

        if (scale.TickFormat is { } format && ListExact(domain, scale, format) is { IsEmpty: false } exact)
        {
            return exact;
        }

        return [.. Ticks.ListExact(domain, MaxIntervals, scale.Kind, scale.WholeNumbers, static _ => true).Select(ticks => Write(ticks, scale))];
    }

    /// <summary>Returns the ticks that the caller asked for, or null if layout chooses them.</summary>
    public ImmutableArray<Tick>? Requested(PreparedScale scale, PreparedDomain domain)
    {
        if (scale.RequestedTicks is not { } requested)
        {
            return null;
        }

        if (scale.Kind == ScaleKind.Utc && !scale.LiteralTickLabels)
        {
            return UtcTicks.Label(requested, domain, text.Culture, scale.TickFormat);
        }

        var ticks = ImmutableArray.CreateRange(requested, tick => new Tick(tick.Value, tick.Fraction, tick.Label!));
        if (scale.TickFormat is { } format)
        {
            // Round what a reader would see without a format. The exact value of a double can be on the other side of a half.
            return Write(ticks, format, [.. ticks.Select(tick => ExactNumber.FromText(tick.Label))]);
        }

        return scale.LiteralTickLabels ? ticks : Localize(ticks);
    }

    /// <summary>Writes the numbers of automatic ticks in the culture of the reader.</summary>
    public ImmutableArray<Tick> Localize(ImmutableArray<Tick> ticks)
    {
        var labels = Localize([.. ticks.Select(tick => tick.Label)]);
        return [.. ticks.Select((tick, i) => tick with { Label = labels[i] })];
    }

    /// <summary>Writes the numbers of one axis or contour layer in the culture. No two of them are the same.</summary>
    public ImmutableArray<string> Localize(ImmutableArray<string> numbers)
    {
        var format = text.Culture.NumberFormat;
        if (format.NegativeSign == "-" && format.PositiveSign == "+" && format.NumberDecimalSeparator == ".")
        {
            return numbers;
        }

        // A custom sign can disappear or make two different values read alike. Keep the whole axis or layer consistent.
        if (string.IsNullOrWhiteSpace(format.NegativeSign))
        {
            return numbers;
        }

        var localized = ImmutableArray.CreateRange(numbers, text.Format);
        return localized.Distinct(StringComparer.Ordinal).Count() == numbers.Length ? localized : numbers;
    }

    /// <summary>Describes two ticks with one label or, if there are none, an automatic tick whose label is rounded or cut short.</summary>
    public static string? FindMisleadingLabel(ImmutableArray<Tick> ticks, TickFormat format, bool automatic)
    {
        var reason = format.IsUtc
            ? "No automatic ticks have clear labels in this format. "
            : "No automatic ticks fit the format without rounding. ";

        if (FindRepeatedLabel(ticks) is { } repeated)
        {
            var label = MessageText.Describe(repeated);
            return automatic ? $"{reason}Two ticks would both read '{label}'" : $"Two chosen ticks both read '{label}'";
        }

        return !automatic ? null : ticks.Where(tick => !format.IsExact(tick.Value))
            .Select(tick => $"{reason}The tick at {(format.IsUtc ? UtcInstant.Describe(tick.Value) : tick.Value.ToString())} would read '{MessageText.Describe(tick.Label)}'")
            .FirstOrDefault();
    }

    private static string? FindRepeatedLabel(ImmutableArray<Tick> ticks)
    {
        // Equal numbers are neighbors, but the same time can come back a day later.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return ticks.Select(tick => tick.Label).FirstOrDefault(label => !seen.Add(label));
    }

    private ImmutableArray<Tick> Write(ImmutableArray<Tick> ticks, PreparedScale scale) =>
        scale.TickFormat is { } format ? Write(ticks, format, [.. ticks.Select(tick => tick.Value)]) : Localize(ticks);

    private ImmutableArray<Tick> Write(ImmutableArray<Tick> ticks, TickFormat format, ExactNumber[] values)
    {
        var labels = format.Write(values, text.Culture);
        return [.. ticks.Select((tick, i) => tick with { Label = labels[i] })];
    }
}
