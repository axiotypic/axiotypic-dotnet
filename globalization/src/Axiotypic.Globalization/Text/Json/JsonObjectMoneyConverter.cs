// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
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
/// <para>
/// An <c>amount</c> or <c>currency</c> that takes more than 256 bytes in the JSON is refused.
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

    /// <summary>
    /// The most text to read for one value, in bytes here and in characters in <see cref="JsonStringMoneyConverter"/>.
    /// The longest text either converter writes has 35 characters, which take 210 bytes if each one is escaped.
    /// </summary>
    internal const int MaxTextLength = 256;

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
        CurrencyCode? currency = null;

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

            var caseInsensitive = options?.PropertyNameCaseInsensitive ?? false;

            if (PropertyNameEquals(ref reader, AmountPropertyName, caseInsensitive))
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
            else if (PropertyNameEquals(ref reader, CurrencyPropertyName, caseInsensitive))
            {
                if (currency.HasValue)
                {
                    throw new JsonException("Duplicate 'currency' property reading Money.");
                }

                if (!reader.Read())
                {
                    throw new JsonException("Unexpected end of JSON for Money.");
                }

                currency = ReadCurrency(ref reader);
            }
            // Not Skip, which throws unless the reader is on the last block of a stream.
            else if (!reader.TrySkip())
            {
                throw new JsonException("Unexpected end of JSON for Money.");
            }
        }

        throw new JsonException("Unexpected end of JSON for Money.");
    }

    private static bool PropertyNameEquals(
        ref Utf8JsonReader reader,
        ReadOnlySpan<byte> expected,
        bool caseInsensitive)
    {
        if (reader.ValueTextEquals(expected))
        {
            return true;
        }

        // Room for either name with each character escaped. A longer name matches neither.
        Span<byte> name = stackalloc byte[48];

        return caseInsensitive
            && TryCopyText(ref reader, name, out var length)
            && Ascii.EqualsIgnoreCase(name[..length], expected);
    }

    /// <summary>Copies the unescaped text of a string or property name, unless it may be too long.</summary>
    private static bool TryCopyText(ref Utf8JsonReader reader, scoped Span<byte> destination, out int length)
    {
        // Text is never longer once it is unescaped.
        if (GetRawLength(ref reader) > destination.Length)
        {
            length = 0;
            return false;
        }

        length = reader.CopyString(destination);
        return true;
    }

    private static long GetRawLength(ref Utf8JsonReader reader)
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
                Span<byte> text = stackalloc byte[MaxTextLength];
                if (!TryCopyText(ref reader, text, out var length)
                    || !decimal.TryParse(text[..length], AmountNumberStyle, CultureInfo.InvariantCulture, out var fromString))
                {
                    throw new JsonException("Money 'amount' is not a valid decimal string.");
                }
                return fromString;
            }
            case JsonTokenType.Number:
            {
                // TryGetDecimal copies a number that is split across segments, however long it is.
                if (GetRawLength(ref reader) > MaxTextLength || !reader.TryGetDecimal(out var fromNumber))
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

        Span<byte> text = stackalloc byte[MaxTextLength];
        CurrencyCode code = default;
        if (!TryCopyText(ref reader, text, out var length)
            || (length > 0 && !CurrencyCode.TryParse(text[..length], CultureInfo.InvariantCulture, out code)))
        {
            throw new JsonException("Money 'currency' is not a valid ISO 4217 code.");
        }

        return code;
    }
}
