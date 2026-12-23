// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <typeparamref name="TValue"/> as a JSON string,
/// using <see cref="ISpanParsable{TSelf}"/> and <see cref="ISpanFormattable"/> on the value to parse and
/// format characters within stack- or pool-allocated buffers. The decoded value is limited by
/// <see cref="ISpanSerializable{TSelf}.MaxSerializedCharLength"/>. Also supports use as a JSON property name.
/// </summary>
public sealed class JsonSpanSerializableValueConverter<TValue, T> : JsonConverter<TValue>
    where T : IEquatable<T>, ISpanParsable<T>, ISpanFormattable
    where TValue : struct, IValue<TValue, T>, ISpanSerializable<TValue>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonSpanSerializableValueConverter<TValue, T> Default = new();

    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.PropertyName))
        {
            throw new JsonException($"Could not convert {typeof(TValue).Name} value.");
        }

        var maxLength = TValue.MaxSerializedCharLength;

        var length = JsonEscapedValue.GetBufferLength<TValue>(ref reader, maxLength, utf8: false);
        var rented = SpanOwner<char>.Empty;
        Span<char> buffer = MemoryThresholds.CanStackalloc<char>(length)
            ? stackalloc char[length]
            : (rented = SpanOwner<char>.Allocate(length)).Span;

        using (rented)
        {
            var chars = reader.CopyString(buffer);

            if (chars > maxLength)
            {
                JsonEscapedValue.ThrowValueTooLong<TValue>();
            }

            return TValue.TryParse(buffer[..chars], CultureInfo.InvariantCulture, out var value)
                ? value
                : throw new JsonException($"Could not convert {typeof(TValue).Name} value.");
        }
    }

    /// <inheritdoc/>
    public override TValue ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return Read(ref reader, typeToConvert, options);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        Write(writer, value, asPropertyName: false);
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, [DisallowNull] TValue value, JsonSerializerOptions options)
    {
        Write(writer, value, asPropertyName: true);
    }

    private static void Write(Utf8JsonWriter writer, TValue value, bool asPropertyName)
    {
        ArgumentNullException.ThrowIfNull(writer);

        var rented = SpanOwner<char>.Empty;

        var length = TValue.MaxSerializedCharLength;

        Span<char> buffer = MemoryThresholds.CanStackalloc<char>(length)
            ? stackalloc char[length]
            : (rented = SpanOwner<char>.Allocate(length)).Span;

        using (rented)
        {
            if (value.TryFormat(buffer, out var charsWritten, default, CultureInfo.InvariantCulture))
            {
                if (asPropertyName)
                {
                    writer.WritePropertyName(buffer[..charsWritten]);
                }
                else
                {
                    writer.WriteStringValue(buffer[..charsWritten]);
                }
            }
            else
            {
                throw new FormatException($"Could not convert {typeof(TValue).Name} value.");
            }
        }
    }
}
