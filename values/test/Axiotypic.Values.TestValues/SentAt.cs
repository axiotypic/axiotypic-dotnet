// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

/// <summary>
/// A <see cref="DateTimeOffset"/> with its own text, which keeps the whole value.
/// </summary>
[ComparableValue(Json = ValueJson.String, MaxSerializedCharLength = 33)]
public readonly partial struct SentAt : IComparableValue<SentAt, DateTimeOffset>
{
    public static bool IsValidValue(DateTimeOffset value)
    {
        return true;
    }

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        return _value.TryFormat(destination, out charsWritten, format.IsEmpty ? "O" : format, provider);
    }

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out SentAt result)
    {
        if (DateTimeOffset.TryParseExact(s, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
        {
            return TryFromValue(value, out result);
        }

        result = default;
        return false;
    }
}
