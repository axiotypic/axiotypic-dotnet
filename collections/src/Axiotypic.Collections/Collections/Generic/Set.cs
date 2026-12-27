// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Provides factory methods for creating <see cref="Set{T}"/> instances.
/// </summary>
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
    Justification = "Only Visual Basic reserves this word, and its code can write [Set].")]
public static class Set
{
    /// <summary>
    /// Creates a <see cref="Set{T}"/> wrapping the specified set, or copying it if it is a <see cref="ReadOnlyValueSet{T}"/>.
    /// </summary>
    public static Set<T> Create<T>(ISet<T> set)
    {
        return new Set<T>(set);
    }

    /// <summary>
    /// Creates a <see cref="Set{T}"/> containing the distinct elements of the specified span.
    /// </summary>
    public static Set<T> Create<T>(ReadOnlySpan<T> span)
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
