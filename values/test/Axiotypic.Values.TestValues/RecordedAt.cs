// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A <see cref="DateTime"/> with its own text, which keeps the whole value.
/// </summary>
[ComparableValue(Json = ValueJson.String, MaxSerializedCharLength = 33)]
public readonly partial struct RecordedAt : IComparableValue<RecordedAt, DateTime>
{
    public static bool IsValidValue(DateTime value)
    {
        // The clock skips this local time when summer time starts. Its text would be read back as a later time.
        return value.Kind != DateTimeKind.Local || !TimeZoneInfo.Local.IsInvalidTime(value);
    }

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        return _value.TryFormat(destination, out charsWritten, format.IsEmpty ? "O" : format, provider);
    }

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out RecordedAt result)
    {
        if (DateTime.TryParseExact(s, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value))
        {
            return TryFromValue(value, out result);
        }

        result = default;
        return false;
    }
}
