// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Text.Json.Serialization;

/// <summary>
/// A <see cref="System.Text.Json.Serialization.JsonConverter{T}"/> that reads and writes
/// <see cref="CharSequence"/> values as JSON strings.
/// </summary>
public sealed class JsonStringCharSequenceConverter : SpanParsableCharWritingJsonConverter<CharSequence>
{
    /// <summary>
    /// The default instance of the converter.
    /// </summary>
    public static readonly JsonStringCharSequenceConverter Default = new();

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(CharSequence value)
    {
        return value.Length;
    }

    private protected override void WriteCore(Utf8JsonWriter writer, CharSequence value, bool asPropertyName)
    {
        ArgumentNullException.ThrowIfNull(writer);
        WriteText(writer, value.Span, asPropertyName);
    }
}
