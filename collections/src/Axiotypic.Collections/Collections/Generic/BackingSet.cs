// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Finds the set behind one of this library's wrappers.
/// </summary>
internal static class BackingSet
{
    /// <summary>
    /// Returns the set that holds the items of <paramref name="items"/>, or <paramref name="items"/> itself if it is
    /// not a wrapper. <see cref="HashSet{T}"/> compares itself with another <see cref="HashSet{T}"/> by lookup, and
    /// copies one without hashing its items again, but must enumerate any other sequence.
    /// </summary>
    /// <remarks>
    /// Overlaps, UnionWith and ExceptWith gain nothing from this, because they enumerate their argument in any case.
    /// </remarks>
    public static IEnumerable<T> Unwrap<T>(IEnumerable<T> items)
    {
        // Subclasses can reimplement the set interfaces with a different view of the items.
        return items switch
        {
            ValueSet<T> set when set.GetType() == typeof(ValueSet<T>) => set.InnerSet,
            ReadOnlyValueSet<T> set when set.GetType() == typeof(ReadOnlyValueSet<T>) => set.InnerSet,
            Set<T> { InnerSet: { } inner } set when set.GetType() == typeof(Set<T>) => Unwrap(inner),
            ReadOnlyWrappedSet<T> { InnerSet: { } inner } set when set.GetType() == typeof(ReadOnlyWrappedSet<T>) => Unwrap(inner),
            _ => items
        };
    }
}
