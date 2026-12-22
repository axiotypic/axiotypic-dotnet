// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Language.Annotations.Serialization;

/// <summary>
/// JSON converter that serializes <see cref="AttributeValue"/> values as their parsable string representation.
/// </summary>
public class JsonStringAttributeValueConverter : SpanParsableCharWritingJsonConverter<AttributeValue>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringAttributeValueConverter Default = new();

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(AttributeValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.GetCharCount();
    }
}
