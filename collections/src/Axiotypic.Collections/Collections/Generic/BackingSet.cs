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
    /// Pass the result only to a method of the framework's own set types. Other code could keep it, and then change a
    /// read-only set.
    /// </remarks>
    public static IEnumerable<T> Unwrap<T>(IEnumerable<T> items)
    {
        var current = items;
        while (GetInner(current) is { } inner)
        {
            current = inner;
        }

        // A subclass can enumerate different items from those it stores, which is what the framework's sets read.
        return IsPlain<T>(current) ? current : items;
    }

    /// <summary>
    /// Unwraps <paramref name="items"/> for a method of <paramref name="receiver"/>, if that is exactly a
    /// <see cref="HashSet{T}"/> or a <see cref="SortedSet{T}"/>. Otherwise returns <paramref name="items"/>.
    /// </summary>
    /// <remarks>
    /// A caller can supply any other receiver, and it could keep the inner set. A range from
    /// <see cref="SortedSet{T}.GetViewBetween"/> fails when it is compared with a sorted set that goes outside the range.
    /// Overlaps and UnionWith gain nothing from this, because they enumerate their argument in any case.
    /// </remarks>
    public static IEnumerable<T> UnwrapFor<T>(IEnumerable<T> receiver, IEnumerable<T> items)
    {
        return IsPlain<T>(receiver) ? Unwrap(items) : items;
    }

    private static bool IsPlain<T>(IEnumerable<T>? set)
    {
        var type = set?.GetType();
        return type == typeof(HashSet<T>) || type == typeof(SortedSet<T>);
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
