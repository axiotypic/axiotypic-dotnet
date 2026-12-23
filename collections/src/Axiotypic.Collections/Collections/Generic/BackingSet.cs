// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Finds the set behind one of this library's wrappers.
/// </summary>
internal static class BackingSet
{
    /// <summary>
    /// Returns the <see cref="HashSet{T}"/> or <see cref="SortedSet{T}"/> that holds the items of
    /// <paramref name="items"/>, or <paramref name="items"/> itself if there is none. These types compare themselves
    /// with another set of the same type faster than with any other sequence, and <see cref="HashSet{T}"/> copies one
    /// without hashing its items again.
    /// </summary>
    /// <remarks>
    /// Overlaps, UnionWith and ExceptWith gain nothing from this, because they enumerate their argument in any case.
    /// </remarks>
    public static IEnumerable<T> Unwrap<T>(IEnumerable<T> items)
    {
        var current = items;
        while (GetInner(current) is { } inner)
        {
            current = inner;
        }

        // A subclass can enumerate different items from those it stores, which is what the framework's sets read.
        return current switch
        {
            HashSet<T> set when set.GetType() == typeof(HashSet<T>) => set,
            SortedSet<T> set when set.GetType() == typeof(SortedSet<T>) => set,
            _ => items
        };
    }

    private static IEnumerable<T>? GetInner<T>(IEnumerable<T> items)
    {
        // Subclasses of the wrappers can also enumerate different items.
        return items switch
        {
            ValueSet<T> set when set.GetType() == typeof(ValueSet<T>) => set.InnerSet,
            ReadOnlyValueSet<T> set when set.GetType() == typeof(ReadOnlyValueSet<T>) => set.InnerSet,
            Set<T> set when set.GetType() == typeof(Set<T>) => set.InnerSet,
            ReadOnlyWrappedSet<T> set when set.GetType() == typeof(ReadOnlyWrappedSet<T>) => set.InnerSet,
            _ => null
        };
    }
}
