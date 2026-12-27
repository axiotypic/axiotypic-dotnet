// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Provides extensions for enumerating <see cref="ReadOnlyMemory{T}"/>.
/// </summary>
public static class ReadOnlyMemoryEnumerator
{
    /// <summary>
    /// Returns a <see cref="ReadOnlyMemoryEnumerator{T}"/> over <paramref name="data"/>.
    /// </summary>
    public static ReadOnlyMemoryEnumerator<T> GetEnumerator<T>(this ReadOnlyMemory<T> data)
    {
        return new(data);
    }
}
