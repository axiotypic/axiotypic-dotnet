// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Text.Json.Serialization;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// A <see cref="System.Text.Json.Serialization.JsonConverter{T}"/> that reads and writes
/// <see cref="LikePattern"/> as a JSON string using its <see cref="ISpanParsable{TSelf}"/>
/// and <see cref="ISpanFormattable"/> implementations.
/// </summary>
public class JsonStringLikePatternConverter : SpanParsableCharWritingJsonConverter<LikePattern>
{
    /// <summary>
    /// A converter for <see cref="Label"/>, not for <see cref="LikePattern"/>, kept so that existing code compiles.
    /// </summary>
    [Obsolete("Use Instance instead.")]
    public static readonly JsonStringLabelConverter Default = new();

    /// <summary>
    /// Gets a shared default instance of <see cref="JsonStringLikePatternConverter"/>.
    /// </summary>
    public static JsonStringLikePatternConverter Instance { get; } = new();

    /// <inheritdoc/>
    protected override int MaxCharCountToRead => LikePattern.MaxLength;

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(LikePattern value)
    {
        return LikePattern.MaxLength;
    }
}
