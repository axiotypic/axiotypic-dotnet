// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Text.Json.Serialization;

/// <summary>
/// A <see cref="System.Text.Json.Serialization.JsonConverter{T}"/> that reads and writes
/// <see cref="Range{T}"/> values as JSON strings.
/// </summary>
public class JsonStringRangeConverter<T> : SpanParsableCharWritingJsonConverter<Range<T>>
    where T : INumber<T>, IMinMaxValue<T>
{
    /// <summary>
    /// The default instance of the converter.
    /// </summary>
    public static readonly JsonStringRangeConverter<T> Default = new();

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(Range<T> value)
    {
        return 128;
    }

    // A derived formatter can add text even when the plain range fits. Allow one extra buffer's
    // worth of characters on a single retry, since false can also mean the formatter refused the value.
    private protected override int GetRetryCharCount(Range<T> value, int initialCount)
    {
        long plainLength = value.ToString(FormatString, FormatProvider).Length;
        return (int)Math.Min(Array.MaxLength, Math.Max(plainLength, initialCount) + initialCount);
    }
}
