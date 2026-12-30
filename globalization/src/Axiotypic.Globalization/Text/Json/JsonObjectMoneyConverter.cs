// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Globalization.Text.Json;

/// <summary>
/// Writes <see cref="Money"/> as an object such as
/// <c>{"amount": "1234.56", "currency": "GBP"}</c>.
/// </summary>
/// <remarks>
/// <para>
/// This is the default converter for <see cref="Money"/>. A string preserves the amount's decimal digits
/// for readers that would parse JSON numbers as <see cref="double"/>. The default value has amount
/// <c>"0"</c> and an empty currency.
/// </para>
/// <para>
/// Reads accept a string or number for <c>amount</c>. Each of <c>amount</c> and <c>currency</c> must appear
/// once and take at most 256 bytes in the JSON, excluding quotes. Other properties are ignored.
/// </para>
/// <para>
/// Reads also accept a single string such as <c>"GBP 1234.56"</c>. To write that form, apply
/// <see cref="JsonStringMoneyConverter"/> to the property with <see cref="JsonConverterAttribute"/>.
/// </para>
/// </remarks>
public sealed class JsonObjectMoneyConverter : JsonConverter<Money>
{
    /// <summary>The shared default instance.</summary>
    public static readonly JsonObjectMoneyConverter Default = new();

    // Both JSON forms use the invariant culture and refuse thousands separators, even in the usual places.
    internal const NumberStyles AmountNumberStyle = Money.AmountNumberStyle & ~NumberStyles.AllowThousands;

    /// <summary>
    /// The most text to read for one value, in bytes here and in characters in <see cref="JsonStringMoneyConverter"/>.
    /// The longest text either converter writes has 35 characters, which take 210 bytes if each one is escaped.
    /// </summary>
    internal const int MaxTextLength = 256;

    private static ReadOnlySpan<byte> AmountPropertyName => "amount"u8;
    private static ReadOnlySpan<byte> CurrencyPropertyName => "currency"u8;

    private enum Property { Unknown, Amount, Currency }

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
        CurrencyCode? currency = null;
        var caseInsensitive = options?.PropertyNameCaseInsensitive ?? false;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (amount is null || currency is null)
                {
                    throw new JsonException("Money requires both 'amount' and 'currency' properties.");
                }

                if (currency.Value == default)
                {
                    if (amount.Value != decimal.Zero)
                    {
                        throw new JsonException("Money 'currency' may only be empty when 'amount' is zero.");
                    }

                    return default;
                }

                return new Money(amount.Value, currency.Value);
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                throw new JsonException("Unexpected token reading Money.");
            }

            var property = ReadPropertyName(ref reader, caseInsensitive);
            if (!reader.Read())
            {
                throw new JsonException("Unexpected end of JSON for Money.");
            }

            switch (property)
            {
                case Property.Amount:
                    amount = amount.HasValue
                        ? throw new JsonException("Duplicate 'amount' property reading Money.")
                        : ReadAmount(ref reader);
                    break;
                case Property.Currency:
                    currency = currency.HasValue
                        ? throw new JsonException("Duplicate 'currency' property reading Money.")
                        : ReadCurrency(ref reader);
                    break;
                case Property.Unknown:
                    // Skip requires a final block. A stream can have more blocks to come.
                    if (!reader.TrySkip())
                    {
                        throw new JsonException("Unexpected end of JSON for Money.");
                    }
                    break;
            }
        }

        throw new JsonException("Unexpected end of JSON for Money.");
    }

    private static Property ReadPropertyName(ref Utf8JsonReader reader, bool caseInsensitive)
    {
        // Even fully escaped, neither name can exceed six bytes per character.
        Span<byte> buffer = stackalloc byte[6 * CurrencyPropertyName.Length];
        if (!TryGetText(in reader, buffer, out var name))
        {
            return Property.Unknown;
        }

        if (Matches(name, AmountPropertyName, caseInsensitive))
        {
            return Property.Amount;
        }

        return Matches(name, CurrencyPropertyName, caseInsensitive) ? Property.Currency : Property.Unknown;

        static bool Matches(ReadOnlySpan<byte> name, ReadOnlySpan<byte> expected, bool ignoreCase)
        {
            return name.Length == expected.Length
                && (name.SequenceEqual(expected) || (ignoreCase && Ascii.EqualsIgnoreCase(name, expected)));
        }
    }

    /// <summary>Reads a string or property name within the raw byte limit set by the buffer.</summary>
    private static bool TryGetText(in Utf8JsonReader reader, Span<byte> buffer, out ReadOnlySpan<byte> text)
    {
        if (GetRawLength(in reader) > buffer.Length)
        {
            text = default;
            return false;
        }

        // The writer emits plain ASCII. CopyString handles escapes, joins segments and validates other UTF-8.
        if (!reader.HasValueSequence && !reader.ValueIsEscaped && Ascii.IsValid(reader.ValueSpan))
        {
            text = reader.ValueSpan;
            return true;
        }

        text = buffer[..CopyText(in reader, buffer)];
        return true;
    }

    private static int CopyText(in Utf8JsonReader reader, Span<byte> buffer)
    {
        try
        {
            return reader.CopyString(buffer);
        }
        catch (InvalidOperationException ex)
        {
            // CopyString reports malformed UTF-8 and unpaired surrogates as invalid operations.
            throw new JsonException("Invalid JSON string encoding.", ex);
        }
    }

    private static long GetRawLength(in Utf8JsonReader reader)
    {
        return reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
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

        ThrowIfNoCurrency(value);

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

    /// <summary>
    /// Refuses an amount that has lost its currency, which would be read back as another amount or not at all.
    /// </summary>
    /// <param name="value">A value that is not the default value.</param>
    internal static void ThrowIfNoCurrency(Money value)
    {
        if (value.CurrencyCode == default)
        {
            throw new JsonException("Cannot write a Money amount that is not zero and has no currency.");
        }
    }

    private static decimal ReadAmount(ref Utf8JsonReader reader)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
            {
                Span<byte> buffer = stackalloc byte[MaxTextLength];
                if (!TryGetText(in reader, buffer, out var text)
                    || !decimal.TryParse(text, AmountNumberStyle, CultureInfo.InvariantCulture, out var fromString))
                {
                    throw new JsonException("Money 'amount' is not a valid decimal string.");
                }
                return fromString;
            }
            case JsonTokenType.Number:
            {
                // TryGetDecimal copies a number that is split across segments, however long it is.
                if (GetRawLength(in reader) > MaxTextLength || !reader.TryGetDecimal(out var fromNumber))
                {
                    throw new JsonException("Money 'amount' is not a valid decimal number.");
                }
                return fromNumber;
            }
            default:
                throw new JsonException("Money 'amount' must be a string or number.");
        }
    }

    /// <summary>Reads a currency code. An empty string gives the default value.</summary>
    private static CurrencyCode ReadCurrency(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Money 'currency' must be a string.");
        }

        Span<byte> buffer = stackalloc byte[MaxTextLength];
        CurrencyCode code = default;
        if (!TryGetText(in reader, buffer, out var text)
            || (!text.IsEmpty && !CurrencyCode.TryParse(text, CultureInfo.InvariantCulture, out code)))
        {
            throw new JsonException("Money 'currency' is not a valid ISO 4217 code.");
        }

        return code;
    }
}
