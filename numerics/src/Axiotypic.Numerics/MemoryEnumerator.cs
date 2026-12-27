// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Provides extensions for enumerating <see cref="Memory{T}"/>.
/// </summary>
public static class MemoryEnumerator
{
    /// <summary>
    /// Returns a <see cref="MemoryEnumerator{T}"/> over <paramref name="data"/>.
    /// </summary>
    public static MemoryEnumerator<T> GetEnumerator<T>(this Memory<T> data)
    {
        return new(data);
    }
}
