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

    // A custom number or format can exceed the initial buffer. Range already knows how to grow it.
    private protected override string FormatLongValue(Range<T> value)
    {
        return value.ToString(FormatString, FormatProvider);
    }
}
