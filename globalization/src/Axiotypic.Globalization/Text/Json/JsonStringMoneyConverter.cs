// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic.Globalization.Text.Json;

/// <summary>
/// JSON converter that reads and writes <see cref="Money"/> values as strings using the invariant culture, such as
/// <c>"GBP 1234.56"</c>.
/// </summary>
/// <remarks>
/// Reads also accept the object form that <see cref="JsonObjectMoneyConverter"/> writes. An amount with thousands
/// separators is refused, and so is a string of more than 256 characters.
/// </remarks>
public sealed class JsonStringMoneyConverter : SpanParsableCharWritingJsonConverter<Money>
{
    /// <summary>The shared default instance.</summary>
    public static readonly JsonStringMoneyConverter Default = new();

    /// <inheritdoc/>
    public override Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.StartObject
            ? JsonObjectMoneyConverter.Default.Read(ref reader, typeToConvert, options)
            : base.Read(ref reader, typeToConvert, options);
    }

    /// <inheritdoc/>
    protected override IFormatProvider FormatProvider => CultureInfo.InvariantCulture;

    /// <inheritdoc/>
    protected override string FormatString => "G";

    /// <inheritdoc/>
    protected override int MaxCharCountToRead => JsonObjectMoneyConverter.MaxTextLength;

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(Money value)
    {
        if (value.IsDefault)
        {
            return 0;
        }

        if (value.CurrencyCode == default)
        {
            throw new JsonException("Cannot serialize a non-zero Money value with an uninitialized CurrencyCode.");
        }

        return Money.MaxLengthAsString;
    }

    /// <inheritdoc/>
    protected override bool TryParse(ReadOnlySpan<char> data, out Money value)
    {
        if (data.IsEmpty)
        {
            value = default;
            return true;
        }

        return Money.TryParse(data, JsonObjectMoneyConverter.AmountNumberStyle, FormatProvider, out value);
    }
}
