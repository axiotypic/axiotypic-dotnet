// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Values.Primitives.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> for fixed-size ASCII character struct types that implement
/// <see cref="IUtf8SpanSerializable{T}"/>, reading and writing values as JSON strings.
/// </summary>
public sealed class JsonStringAsciiCharNConverter<T> : SpanParsableByteWritingJsonConverter<T>
    where T : struct, IUtf8SpanSerializable<T>
{
    private protected override int MaxByteCountToRead => T.MaxSerializedByteLength;

    /// <inheritdoc/>
    protected override int GetMaxByteCountToWrite(T value)
    {
        return T.MaxSerializedByteLength;
    }
}
