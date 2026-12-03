// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Values.Primitives;

/// <summary>
/// Indicates that a type can be written to and read from a span of bytes.
/// </summary>
/// <typeparam name="TSelf">The type that implements this interface.</typeparam>
public interface IUtf8SpanSerializable<TSelf> : IUtf8SpanParsable<TSelf>, IUtf8SpanFormattable
    where TSelf : IUtf8SpanSerializable<TSelf>
{
    /// <summary>
    /// Gets the maximum number of bytes that a value can be serialized to.
    /// </summary>
    static abstract int MaxSerializedByteLength { get; }
}
