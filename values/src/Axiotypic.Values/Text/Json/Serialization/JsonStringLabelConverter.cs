// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Text.Json.Serialization;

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

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is uninitialized, and
    /// <see cref="CharWritingJsonConverter{TValue}.TryParse"/> does not accept its text.</exception>
    protected override bool TryFormat(Label value, Span<char> data, out int charsWritten)
    {
        if (!base.TryFormat(value, data, out charsWritten))
        {
            return false;
        }

        // A derived converter can accept empty text.
        if (!value.IsInitialized && !TryParse(data[..charsWritten], out _))
        {
            UninitializedValue.ThrowCannotWrite<Label>();
        }

        return true;
    }
}
