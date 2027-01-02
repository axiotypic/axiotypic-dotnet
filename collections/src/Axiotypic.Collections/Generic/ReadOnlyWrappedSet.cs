// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Creates <see cref="ReadOnlyWrappedSet{T}"/> instances.
/// </summary>
public static class ReadOnlyWrappedSet
{
    /// <summary>
    /// Creates a <see cref="ReadOnlyWrappedSet{T}"/> wrapping the specified set.
    /// </summary>
    public static ReadOnlyWrappedSet<T> Create<T>(IReadOnlySet<T> set)
    {
        return new ReadOnlyWrappedSet<T>(set);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyWrappedSet{T}"/> containing the distinct elements of the specified span.
    /// </summary>
    public static ReadOnlyWrappedSet<T> Create<T>(ReadOnlySpan<T> span)
    {
        return span.IsEmpty ? ReadOnlyWrappedSet<T>.Empty : new(WrappedSet.CreateHashSet(span));
    }
}
