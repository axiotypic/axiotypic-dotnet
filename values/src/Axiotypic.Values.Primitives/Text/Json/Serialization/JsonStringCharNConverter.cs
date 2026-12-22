// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Values.Primitives.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> for fixed-size character struct types that implement
/// <see cref="ISpanSerializable{T}"/>, reading and writing values as JSON strings.
/// </summary>
public sealed class JsonStringCharNConverter<T> : SpanParsableCharWritingJsonConverter<T>
    where T : struct, ISpanSerializable<T>
{
    /// <inheritdoc/>
    protected override int MaxCharCountToRead => T.MaxSerializedCharLength;

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(T value)
    {
        return T.MaxSerializedCharLength;
    }
}
