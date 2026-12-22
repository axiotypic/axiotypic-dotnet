// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Language.Annotations.Serialization;

/// <summary>
/// JSON converter that serializes <see cref="WordFeatureCollection"/> values as their parsable string representation.
/// </summary>
public class JsonStringWordFeatureCollectionConverter
    : SpanParsableCharWritingJsonConverter<WordFeatureCollection>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringWordFeatureCollectionConverter Default = new();

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(WordFeatureCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Count == 0
            ? 0
            : value.Sum(v => v.GetCharCount()) + value.Count - 1;
    }
}
