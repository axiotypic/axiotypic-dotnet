// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// A <see cref="System.Text.Json.Serialization.JsonConverter{T}"/> that reads and writes
/// <see cref="Range{T}"/> values as JSON strings.
/// </summary>
public class JsonStringRangeConverter<T> : SpanParsableCharWritingJsonConverter<Range<T>>
    where T : INumber<T>, IMinMaxValue<T>
{
    /// <summary>
    /// The default instance of the converter.
    /// </summary>
    public static readonly JsonStringRangeConverter<T> Default = new();

    /// <inheritdoc/>
    protected override int GetMaxCharCountToWrite(Range<T> value)
    {
        return 128;
    }
}
