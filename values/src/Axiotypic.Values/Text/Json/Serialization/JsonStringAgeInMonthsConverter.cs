// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="System.Text.Json.Serialization.JsonConverter{T}"/> that reads and writes
/// <see cref="AgeInMonths"/> as a JSON string using its <see cref="ISpanParsable{TSelf}"/>
/// and <see cref="ISpanFormattable"/> implementations.
/// </summary>
public class JsonStringAgeInMonthsConverter : SpanParsableCharWritingJsonConverter<AgeInMonths>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringAgeInMonthsConverter Default = new();

    /// <inheritdoc/>
    /// <remarks>White space around the value counts towards the limit.</remarks>
    protected override int MaxCharCountToRead => JsonEscapedValue.MaxPaddedLength;

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(AgeInMonths value)
    {
        return 16;
    }
}
