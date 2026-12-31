// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// Reads and writes <typeparamref name="TValue"/> as a JSON string or property name using the invariant culture.
/// Text must be well-formed UTF-16 and fit within <see cref="ISpanSerializable{TSelf}.MaxSerializedCharLength"/>.
/// </summary>
/// <remarks>
/// Writing an uninitialized instance throws <see cref="InvalidOperationException"/> if the text could not be read back.
/// If <typeparamref name="TValue"/> sets <see cref="ValueAttribute.RejectDefault"/>, it always throws.
/// </remarks>
public sealed class JsonSpanSerializableValueConverter<TValue, T> : JsonConverter<TValue>
    where T : IEquatable<T>, ISpanParsable<T>, ISpanFormattable
    where TValue : struct, IValue<TValue, T>, ISpanSerializable<TValue>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonSpanSerializableValueConverter<TValue, T> Default = new();

    private static readonly ValueConverter s_converter = new();

    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return s_converter.Read(ref reader, typeToConvert, options);
    }

    /// <inheritdoc/>
    public override TValue ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return s_converter.ReadAsPropertyName(ref reader, typeToConvert, options);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        s_converter.Write(writer, value, options);
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, [DisallowNull] TValue value, JsonSerializerOptions options)
    {
        s_converter.WriteAsPropertyName(writer, value, options);
    }

    // Share the core converter's decoding, size checks and key handling without changing the public base class.
    private sealed class ValueConverter : SpanParsableCharWritingJsonConverter<TValue>
    {
        protected override int MaxCharCountToRead => TValue.MaxSerializedCharLength;

        protected override int GetMaxCharCountToWrite(TValue value)
        {
            // A custom formatter can accept a default that the wrapper rejects. The conversion checks it.
            _ = TValue.ConvertTo(value);

            var length = TValue.MaxSerializedCharLength;
            // The base class writes an empty string without calling the formatter for a zero-sized buffer.
            // A wrapper still needs to validate the value, for example if it rejects its default.
            if (length < 0 || (length == 0 && !TryFormat(value, [], out _)))
            {
                throw new FormatException($"Could not convert {typeof(TValue).Name} value.");
            }

            return length;
        }

        protected override bool TryFormat(TValue value, Span<char> data, out int charsWritten)
        {
            if (!base.TryFormat(value, data, out charsWritten))
            {
                return false;
            }

            // Parse the text, because IsValidValue can accept a default whose text cannot be read, or reject one whose text can.
            if (value.Equals(default) && !TryParse(data[..charsWritten], out _))
            {
                UninitializedValue.ThrowCannotWrite<TValue>();
            }

            return true;
        }
    }
}
