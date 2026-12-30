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
/// The empty string represents the default value. Reads also accept the object form that
/// <see cref="JsonObjectMoneyConverter"/> writes. Both forms refuse thousands separators.
/// The single string can contain at most 256 characters after unescaping.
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

        JsonObjectMoneyConverter.ThrowIfNoCurrency(value);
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
