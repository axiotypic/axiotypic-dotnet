// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Provides factory methods for creating <see cref="WrappedSet{T}"/> instances.
/// </summary>
public static class WrappedSet
{
    /// <summary>
    /// Creates a <see cref="WrappedSet{T}"/> wrapping the specified set, or copying it if it is a <see cref="ReadOnlyValueSet{T}"/>.
    /// </summary>
    public static WrappedSet<T> Create<T>(ISet<T> set)
    {
        return new WrappedSet<T>(set);
    }

    /// <summary>
    /// Creates a <see cref="WrappedSet{T}"/> containing the distinct elements of the specified span.
    /// </summary>
    public static WrappedSet<T> Create<T>(ReadOnlySpan<T> span)
    {
        return new(CreateHashSet(span));
    }

    internal static HashSet<T> CreateHashSet<T>(ReadOnlySpan<T> span)
    {
        var set = new HashSet<T>(span.Length);
        foreach (var item in span)
        {
            _ = set.Add(item);
        }

        return set;
    }
}
