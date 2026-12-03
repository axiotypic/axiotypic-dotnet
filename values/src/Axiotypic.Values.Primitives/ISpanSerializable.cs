// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Values.Primitives;

/// <summary>
/// Indicates that a type can be written to and read from a span of characters.
/// </summary>
/// <typeparam name="TSelf">The type that implements this interface.</typeparam>
public interface ISpanSerializable<TSelf> : ISpanParsable<TSelf>, ISpanFormattable
    where TSelf : ISpanSerializable<TSelf>
{
    /// <summary>
    /// Gets the maximum number of characters that a value of type
    /// <typeparamref name="TSelf"/> may be serialized to.
    /// </summary>
    static abstract int MaxSerializedCharLength { get; }
}
