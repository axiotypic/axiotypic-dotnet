// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <typeparamref name="TValue"/> as a JSON number
/// using its underlying <see cref="ulong"/> representation. Property names must be decimal digits
/// with no sign, whitespace or redundant leading zeros.
/// </summary>
public class JsonUInt64ValueConverter<TValue> : JsonConverter<TValue>
    where TValue : struct, IValue<TValue, ulong>
{
    private const int MaxDigits = 20;

    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return JsonNumberValue.Create<TValue, ulong>(reader.GetUInt64());
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(JsonNumberValue.GetNumber<TValue, ulong>(value));
    }

    /// <inheritdoc/>
    public override TValue ReadAsPropertyName(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.PropertyName)
        {
            throw new JsonException($"Expected a property name for {typeof(TValue).Name}.");
        }

        var length = JsonEscapedValue.GetBufferLength<TValue>(ref reader, MaxDigits, utf8: true);
        Span<byte> buffer = stackalloc byte[length];
        var name = buffer[..JsonEscapedValue.CopyUtf8(ref reader, buffer)];

        // TryParse alone would accept leading zeros and trailing nulls, giving one key several spellings.
        if (name.Length is 0 or > MaxDigits
            || (name.Length > 1 && name[0] == (byte)'0')
            || name.ContainsAnyExceptInRange((byte)'0', (byte)'9')
            || !ulong.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || !TValue.TryFromValue(value, out var result))
        {
            throw new JsonException($"Invalid property name for {typeof(TValue).Name}.");
        }

        return result;
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        Span<char> buffer = stackalloc char[MaxDigits];

        var number = JsonNumberValue.GetNumber<TValue, ulong>(value);
        var result = number.TryFormat(buffer, out var charsWritten, provider: CultureInfo.InvariantCulture);
        Debug.Assert(result);

        writer.WritePropertyName(buffer[..charsWritten]);
    }
}
