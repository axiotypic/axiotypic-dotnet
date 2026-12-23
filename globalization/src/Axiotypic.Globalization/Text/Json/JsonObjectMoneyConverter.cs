// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Globalization.Text.Json;

/// <summary>
/// JSON converter that reads and writes <see cref="Money"/> values as objects of the form
/// <c>{"amount": "1234.56", "currency": "GBP"}</c>.
/// </summary>
/// <remarks>
/// <para>
/// This is the default converter registered on <see cref="Money"/>. The <c>amount</c>
/// is emitted as a JSON string (rather than a JSON number) so that consumers parsing
/// via <see cref="double"/> (e.g. JavaScript without a decimal library, Python without
/// <c>Decimal</c>) cannot lose precision.
/// </para>
/// <para>
/// Reads also accept the single-string form that <see cref="JsonStringMoneyConverter"/> writes, such as
/// <c>"GBP 1234.56"</c>. The <c>amount</c> property may be either a JSON string or a JSON
/// number on read. Writes always emit the object form with <c>amount</c> as a string.
/// </para>
/// <para>
/// To write the single-string form for a property, apply
/// <see cref="JsonStringMoneyConverter"/> via <see cref="JsonConverterAttribute"/>.
/// </para>
/// </remarks>
public sealed class JsonObjectMoneyConverter : JsonConverter<Money>
{
    /// <summary>The shared default instance.</summary>
    public static readonly JsonObjectMoneyConverter Default = new();

    /// <summary>
    /// The numbers that JSON amounts can be written as. Thousands separators are refused, because .NET ignores where
    /// they are: <c>"12,50"</c> would be read as 1250.
    /// </summary>
    internal const NumberStyles AmountNumberStyle =
        NumberStyles.AllowDecimalPoint |
        NumberStyles.AllowLeadingSign |
        NumberStyles.AllowExponent |
        NumberStyles.AllowLeadingWhite |
        NumberStyles.AllowTrailingWhite;

    private static ReadOnlySpan<byte> AmountPropertyName => "amount"u8;
    private static ReadOnlySpan<byte> CurrencyPropertyName => "currency"u8;

    /// <inheritdoc/>
    public override Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        // The form JsonStringMoneyConverter writes, such as "GBP 1234.56".
        if (reader.TokenType == JsonTokenType.String)
        {
            return JsonStringMoneyConverter.Default.Read(ref reader, typeToConvert, options);
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected JSON object or string for Money.");
        }

        decimal? amount = null;
        var hasCurrency = false;
        var isEmptyCurrency = false;
        CurrencyCode currency = default;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (amount is null || !hasCurrency)
                {
                    throw new JsonException("Money requires both 'amount' and 'currency' properties.");
                }

                if (isEmptyCurrency)
                {
                    if (amount.Value != decimal.Zero)
                    {
                        throw new JsonException("Money 'currency' may only be empty when 'amount' is zero.");
                    }

                    return default;
                }

                return new Money(amount.Value, currency);
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException("Unexpected token reading Money.");
            }

            var caseInsensitive = options?.PropertyNameCaseInsensitive ?? false;

            if (PropertyEquals(ref reader, AmountPropertyName, "amount", caseInsensitive))
            {
                if (amount.HasValue)
                {
                    throw new JsonException("Duplicate 'amount' property reading Money.");
                }

                if (!reader.Read())
                {
                    throw new JsonException("Unexpected end of JSON for Money.");
                }

                amount = ReadAmount(ref reader);
            }
            else if (PropertyEquals(ref reader, CurrencyPropertyName, "currency", caseInsensitive))
            {
                if (hasCurrency)
                {
                    throw new JsonException("Duplicate 'currency' property reading Money.");
                }

                if (!reader.Read())
                {
                    throw new JsonException("Unexpected end of JSON for Money.");
                }

                currency = ReadCurrency(ref reader, out isEmptyCurrency);
                hasCurrency = true;
            }
            // Not Skip, which throws unless the reader is on the last block of a stream.
            else if (!reader.TrySkip())
            {
                throw new JsonException("Unexpected end of JSON for Money.");
            }
        }

        throw new JsonException("Unexpected end of JSON for Money.");

        static bool PropertyEquals(
            ref Utf8JsonReader reader,
            ReadOnlySpan<byte> utf8Expected,
            string expected,
            bool caseInsensitive)
        {
            if (reader.ValueTextEquals(utf8Expected))
            {
                return true;
            }

            return caseInsensitive
                && string.Equals(reader.GetString(), expected, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Money value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value.IsDefault)
        {
            writer.WriteStartObject();
            writer.WriteString(AmountPropertyName, "0"u8);
            writer.WriteString(CurrencyPropertyName, ReadOnlySpan<byte>.Empty);
            writer.WriteEndObject();
            return;
        }

        if (value.CurrencyCode == default)
        {
            throw new JsonException("Cannot serialize a non-zero Money value with an uninitialized CurrencyCode.");
        }

        writer.WriteStartObject();

        Span<char> amountBuffer = stackalloc char[Money.MaxLengthAsString];
        if (!value.Amount.TryFormat(amountBuffer, out var amountWritten, default, CultureInfo.InvariantCulture))
        {
            throw new JsonException("Could not format Money.Amount.");
        }
        writer.WriteString(AmountPropertyName, amountBuffer[..amountWritten]);

        Span<char> currencyBuffer = stackalloc char[CurrencyCode.Length];
        if (!value.CurrencyCode.TryFormat(currencyBuffer, out var currencyWritten, default, CultureInfo.InvariantCulture))
        {
            throw new JsonException("Could not format Money.CurrencyCode.");
        }
        writer.WriteString(CurrencyPropertyName, currencyBuffer[..currencyWritten]);

        writer.WriteEndObject();
    }

    private static decimal ReadAmount(ref Utf8JsonReader reader)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
            {
                var s = reader.GetString();
                if (s is null
                    || !decimal.TryParse(s, AmountNumberStyle, CultureInfo.InvariantCulture, out var fromString))
                {
                    throw new JsonException("Money 'amount' is not a valid decimal string.");
                }
                return fromString;
            }
            case JsonTokenType.Number:
            {
                if (!reader.TryGetDecimal(out var fromNumber))
                {
                    throw new JsonException("Money 'amount' is not a valid decimal number.");
                }
                return fromNumber;
            }
            default:
                throw new JsonException("Money 'amount' must be a string or number.");
        }
    }

    private static CurrencyCode ReadCurrency(ref Utf8JsonReader reader, out bool isEmpty)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Money 'currency' must be a string.");
        }

        var s = reader.GetString();
        if (s is { Length: 0 })
        {
            isEmpty = true;
            return default;
        }

        if (s is null || !CurrencyCode.TryParse(s, CultureInfo.InvariantCulture, out var code))
        {
            throw new JsonException("Money 'currency' is not a valid ISO 4217 code.");
        }

        isEmpty = false;
        return code;
    }
}
