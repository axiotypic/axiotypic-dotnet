// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Text.Json.Serialization;

namespace Axiotypic.Language.Annotations.Serialization;

/// <summary>
/// JSON converter that serializes <see cref="TokenIndex"/> values as their parsable string representation.
/// </summary>
public class JsonStringTokenIdentifierConverter : SpanParsableCharWritingJsonConverter<TokenIndex>
{
    /// <summary>
    /// A shared default instance of the converter.
    /// </summary>
    public static readonly JsonStringTokenIdentifierConverter Default = new();

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(TokenIndex value)
    {
        return TokenIndex.MaxSerializedCharLength;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException"><paramref name="value"/> is uninitialized, and
    /// <see cref="CharWritingJsonConverter{TValue}.TryParse"/> does not accept its text.</exception>
    protected override bool TryFormat(TokenIndex value, Span<char> data, out int charsWritten)
    {
        if (!base.TryFormat(value, data, out charsWritten))
        {
            return false;
        }

        // A derived converter can accept the text of the default.
        if (value == default && !TryParse(data[..charsWritten], out _))
        {
            throw new InvalidOperationException(
                $"Cannot write an uninitialized {nameof(TokenIndex)} to JSON, because it could not be read back. Use a nullable type for a missing value.");
        }

        return true;
    }
}
