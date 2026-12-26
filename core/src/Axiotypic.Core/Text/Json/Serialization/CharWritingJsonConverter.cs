// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Axiotypic.Runtime.Helpers;
using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Text.Json.Serialization;

/// <summary>
/// Base implementation for a <see cref="JsonConverter"/> that reads and writes values
/// from <see cref="char"/> buffers. Also supports use as a JSON property name.
/// </summary>
/// <remarks>
/// This converter also formats and parses dictionary keys. Values and keys must contain well-formed UTF-16.
/// To keep the .NET format for keys, override <see cref="ReadAsPropertyName"/> and <see cref="WriteAsPropertyName"/>,
/// and forward them to the converter that <c>JsonSerializerOptions.Default.GetConverter</c> returns for the type.
/// </remarks>
public abstract class CharWritingJsonConverter<TValue> : JsonConverter<TValue>
{
    /// <summary>
    /// Returns the maximum number of characters required to format <paramref name="value"/>.
    /// </summary>
    protected abstract int GetMaxCharCountToWrite(TValue value);

    /// <summary>
    /// Gets the maximum number of characters to read, which also bounds the buffer. A longer string is
    /// refused. Override this for a type that has a longest value. The default is no limit.
    /// </summary>
    protected virtual int MaxCharCountToRead => int.MaxValue;

    /// <summary>
    /// Attempts to parse a <typeparamref name="TValue"/> from the supplied character data.
    /// </summary>
    protected abstract bool TryParse(ReadOnlySpan<char> data, [MaybeNullWhen(false)] out TValue value);

    /// <summary>
    /// Attempts to format <paramref name="value"/> as characters into <paramref name="data"/>.
    /// </summary>
    protected abstract bool TryFormat(TValue value, Span<char> data, out int charsWritten);

    /// <inheritdoc/>
    public override TValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadCore(ref reader, JsonTokenType.String);
    }

    /// <inheritdoc/>
    public override TValue ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadCore(ref reader, JsonTokenType.PropertyName);
    }

    private TValue ReadCore(ref Utf8JsonReader reader, JsonTokenType expected)
    {
        if (reader.TokenType != expected)
        {
            ThrowCannotRead();
        }

        var limit = MaxCharCountToRead;
        var rawLength = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        // A UTF-16 code unit takes at most six bytes when escaped, or three as UTF-8.
        if (rawLength > int.MaxValue || rawLength > (long)limit * (reader.ValueIsEscaped ? 6 : 3))
        {
            ThrowCannotRead();
        }

        var valueLength = (int)rawLength;

        var rented = SpanOwner<char>.Empty;

        Span<char> buffer = MemoryThresholds.CanStackalloc<char>(valueLength)
            ? stackalloc char[valueLength]
            : (rented = SpanOwner<char>.Allocate(valueLength)).Span;

        using (rented)
        {
            int written;
            try
            {
                written = reader.CopyString(buffer);
            }
            catch (InvalidOperationException ex)
            {
                // CopyString rejects invalid UTF-8 and unpaired surrogates as it decodes the string.
                throw new JsonException("Invalid JSON string encoding.", ex);
            }

            if (written <= limit && TryParse(buffer[..written], out var value))
            {
                return value;
            }

            ThrowCannotRead();
            return default;
        }
    }

    // JsonException (not FormatException) so ASP.NET Core body binding answers 400 rather than 500:
    // the unparseable value came off the wire. The value is left out because it may be personal data.
    [DoesNotReturn]
    private static void ThrowCannotRead()
    {
        throw new JsonException($"Could not convert {typeof(TValue).Name} value.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TValue value, JsonSerializerOptions options)
    {
        WriteCore(writer, value, asPropertyName: false);
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, [DisallowNull] TValue value, JsonSerializerOptions options)
    {
        WriteCore(writer, value, asPropertyName: true);
    }

    private protected virtual void WriteCore(Utf8JsonWriter writer, TValue value, bool asPropertyName)
    {
        ArgumentNullException.ThrowIfNull(writer);

        var charCount = GetMaxCharCountToWrite(value);

        if (charCount < 1)
        {
            WriteText(writer, [], asPropertyName);
            return;
        }

        var rented = SpanOwner<char>.Empty;

        Span<char> output = MemoryThresholds.CanStackalloc<char>(charCount)
            ? stackalloc char[charCount]
            : (rented = SpanOwner<char>.Allocate(charCount)).Span;

        using (rented)
        {
            if (TryFormat(value, output, out var charsWritten))
            {
                WriteText(writer, output[..charsWritten], asPropertyName);
                return;
            }
        }

        var retryCount = GetRetryCharCount(value, charCount);
        if (retryCount > charCount)
        {
            using var larger = SpanOwner<char>.Allocate(retryCount);
            if (TryFormat(value, larger.Span, out var charsWritten))
            {
                WriteText(writer, larger.Span[..charsWritten], asPropertyName);
                return;
            }
        }

        ThrowHelper.ThrowFormatException($"Could not convert {typeof(TValue).Name} value.");
    }

    private protected virtual int GetRetryCharCount(TValue value, int initialCount) => 0;

    private protected static void WriteText(Utf8JsonWriter writer, ReadOnlySpan<char> text, bool asPropertyName)
    {
        // Replacing an unpaired surrogate could turn distinct keys into the same property name.
        if (!Utf16.IsValid(text))
        {
            throw new JsonException("The formatted value contains an unpaired surrogate.");
        }

        if (asPropertyName)
        {
            writer.WritePropertyName(text);
        }
        else
        {
            writer.WriteStringValue(text);
        }
    }
}
