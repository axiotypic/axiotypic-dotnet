// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <typeparamref name="TValue"/> as a JSON number
/// using its underlying <see cref="ulong"/> representation, and supports use as a JSON property name.
/// </summary>
public class JsonUInt64ValueConverter<TValue> : JsonConverter<TValue>
    where TValue : struct, IValue<TValue, ulong>
{
    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var val = reader.GetUInt64();
        return TValue.TryFromValue(val, out var result)
            ? result
            : throw new JsonException($"Invalid {typeof(TValue).Name} value.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue((ulong)value);
    }

    /// <inheritdoc/>
    public override TValue ReadAsPropertyName(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        var name = reader.GetString();

        if (name is null)
        {
            throw new JsonException("Expected a number as property name.");
        }

        // Only the form that WriteAsPropertyName writes, so that two names cannot give one key.
        if (!ulong.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || name != value.ToString(CultureInfo.InvariantCulture)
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

        Span<char> buffer = stackalloc char[20];

        var result = ((ulong)value).TryFormat(buffer, out var charsWritten, provider: CultureInfo.InvariantCulture);
        Debug.Assert(result);

        writer.WritePropertyName(buffer[..charsWritten]);
    }
}
