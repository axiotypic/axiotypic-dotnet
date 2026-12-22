// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="System.Text.Json.Serialization.JsonConverter{T}"/> that reads and writes
/// <see cref="Label"/> as a JSON string using its <see cref="ISpanParsable{TSelf}"/>
/// and <see cref="ISpanFormattable"/> implementations.
/// </summary>
public class JsonStringLabelConverter : SpanParsableCharWritingJsonConverter<Label>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringLabelConverter Default = new();

    /// <inheritdoc/>
    protected override int MaxCharCountToRead => Label.MaxLength;

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(Label value)
    {
        return Label.MaxLength;
    }
}
