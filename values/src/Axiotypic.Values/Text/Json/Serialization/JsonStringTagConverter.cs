// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="System.Text.Json.Serialization.JsonConverter{T}"/> that reads and writes
/// <see cref="Tag"/> as a JSON string using its <see cref="ISpanParsable{TSelf}"/>
/// and <see cref="ISpanFormattable"/> implementations.
/// </summary>
public class JsonStringTagConverter : SpanParsableCharWritingJsonConverter<Tag>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringTagConverter Default = new();

    /// <inheritdoc/>
    protected override int MaxCharCountToRead => Tag.MaxLength;

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(Tag value)
    {
        return Tag.MaxLength;
    }
}
