// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Apache.Arrow;
using Apache.Arrow.Types;

namespace Axiotypic.DataFrames.Arrow;

internal static class TemporalValues
{
    private static readonly int s_epoch = DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber;

    internal static DateOnly ReadDate(IArrowArray array, int index)
    {
        long days = array switch
        {
            Date32Array dates => dates.Values[index],
            Date64Array dates when dates.Values[index] % TimeSpan.MillisecondsPerDay == 0 =>
                dates.Values[index] / TimeSpan.MillisecondsPerDay,
            _ => throw new InvalidDataException("A date64 value must contain whole days."),
        };
        return DateOnly.FromDayNumber(checked((int)days + s_epoch));
    }

    internal static ValueWriter<DateOnly> Dates() =>
        ValueWriter.Fixed<DateOnly, int>(Date32Type.Default, date => date.DayNumber - s_epoch);

    internal static TimeSpan Offset(string? zone)
    {
        if (zone is "UTC" or "Z" or "+00:00")
        {
            return TimeSpan.Zero;
        }

        if (zone is { Length: 6 } && zone[0] is '+' or '-' &&
            TimeSpan.TryParseExact(zone.AsSpan(1), @"hh\:mm", CultureInfo.InvariantCulture, out var offset)
            && offset <= TimeSpan.FromHours(14))
        {
            return zone[0] == '-' ? -offset : offset;
        }

        throw new InvalidDataException("A timestamp needs UTC or a fixed offset from -14:00 to +14:00.");
    }

    internal static DateTime ReadTime(IArrowArray array, int index)
    {
        var type = (TimestampType)array.Data.DataType;
        var raw = ((TimestampArray)array).Values[index];
        long ticks = type.Unit switch
        {
            TimeUnit.Second => checked(raw * TimeSpan.TicksPerSecond),
            TimeUnit.Millisecond => checked(raw * TimeSpan.TicksPerMillisecond),
            TimeUnit.Microsecond => checked(raw * TimeSpan.TicksPerMicrosecond),
            TimeUnit.Nanosecond when raw % 100 == 0 => raw / 100,
            _ => throw new InvalidDataException("A timestamp must be a whole number of 100 ns ticks."),
        };
        return new DateTime(checked(DateTime.UnixEpoch.Ticks + ticks),
            type.IsTimeZoneAware ? DateTimeKind.Utc : DateTimeKind.Unspecified);
    }

    internal static DateTimeOffset ReadOffset(IArrowArray array, int index) =>
        new DateTimeOffset(ReadTime(array, index)).ToOffset(Offset(((TimestampType)array.Data.DataType).Timezone));

    internal static ValueWriter<DateTime> Times(IEnumerable<DateTime> values)
    {
        DateTimeKind? kind = null;
        foreach (var value in values)
        {
            if (value.Kind == DateTimeKind.Local || (kind ??= value.Kind) != value.Kind)
            {
                throw new InvalidDataException("A DateTime column must be entirely UTC or entirely unspecified.");
            }
        }

        return Timestamps(values, value => value.Ticks, kind == DateTimeKind.Utc ? "UTC" : null);
    }

    internal static ValueWriter<DateTimeOffset> Offsets(IEnumerable<DateTimeOffset> values)
    {
        TimeSpan? offset = null;
        foreach (var value in values)
        {
            if ((offset ??= value.Offset) != value.Offset)
            {
                throw new InvalidDataException("The column has more than one UTC offset.");
            }
        }

        var zone = offset is null || offset == TimeSpan.Zero ? "UTC"
            : (offset < TimeSpan.Zero ? "-" : "+") + offset.Value.Duration().ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        return Timestamps(values, value => value.UtcTicks, zone);
    }

    private static ValueWriter<T> Timestamps<T>(IEnumerable<T> values, Func<T, long> ticks, string? zone)
    {
        // Microseconds cover the .NET date range. Use nanoseconds only for the extra digit of precision.
        bool nanos = values.Any(value => ticks(value) % TimeSpan.TicksPerMicrosecond != 0);
        var type = new TimestampType(nanos ? TimeUnit.Nanosecond : TimeUnit.Microsecond, zone);
        return ValueWriter.Fixed<T, long>(type, value =>
        {
            var delta = ticks(value) - DateTime.UnixEpoch.Ticks;
            return nanos ? checked(delta * 100) : delta / TimeSpan.TicksPerMicrosecond;
        });
    }
}
