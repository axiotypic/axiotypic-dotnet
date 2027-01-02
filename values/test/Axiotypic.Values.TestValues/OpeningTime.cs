// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A <see cref="TimeOnly"/> with its own text, which keeps the whole value.
/// </summary>
[ComparableValue(Json = ValueJson.String, MaxSerializedCharLength = 16)]
public readonly partial struct OpeningTime : IComparableValue<OpeningTime, TimeOnly>
{
    public static bool IsValidValue(TimeOnly value)
    {
        return true;
    }

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        return _value.TryFormat(destination, out charsWritten, format.IsEmpty ? "O" : format, provider);
    }

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out OpeningTime result)
    {
        if (TimeOnly.TryParseExact(s, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
        {
            return TryFromValue(value, out result);
        }

        result = default;
        return false;
    }
}
