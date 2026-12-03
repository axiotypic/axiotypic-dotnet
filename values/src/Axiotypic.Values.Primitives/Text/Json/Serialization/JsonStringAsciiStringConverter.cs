// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Values.Primitives.Text.Json.Serialization;

/// <summary>
/// A <see cref="System.Text.Json.Serialization.JsonConverter{T}"/> that reads and writes
/// <see cref="AsciiString"/> values as JSON strings.
/// </summary>
public sealed class JsonStringAsciiStringConverter : SpanParsableByteWritingJsonConverter<AsciiString>
{
    /// <summary>
    /// The default instance of the converter.
    /// </summary>
    public static readonly JsonStringAsciiStringConverter Default = new();

    /// <inheritdoc/>
    protected override int GetMaxByteCountToWrite(AsciiString value)
    {
        return value.Length;
    }
}
