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
    /// <paramref name="items"/> when the framework can use its storage directly. Otherwise preserves the sequence
    /// that <paramref name="items"/> enumerates.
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

        if (IsPlain(current))
        {
            return current;
        }

        // Framework methods can read a subclass's storage directly and miss the items its enumerator returns.
        return items is HashSet<T> or SortedSet<T> ? Enumerate(items) : items;
    }

    /// <summary>
    /// Unwraps <paramref name="other"/> only for the framework's own sets. A caller-supplied implementation
    /// could keep the inner set and change it.
    /// </summary>
    public static IEnumerable<T> UnwrapFor<T>(IEnumerable<T> receiver, IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (IsPlain(receiver))
        {
            return Unwrap(other);
        }

        // A range from GetViewBetween can reject another sorted set whose bounds extend outside the range.
        return receiver is SortedSet<T> && other is SortedSet<T> ? Enumerate(other) : other;
    }

    /// <summary>
    /// Keeps wrappers intact for UnionWith. When SortedSet merges two trees, it can replace an existing item
    /// with a different one that compares equal. A subclass still needs its enumerator.
    /// </summary>
    public static IEnumerable<T> ForUnion<T>(IEnumerable<T> receiver, IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other is HashSet<T> or SortedSet<T> && !IsPlain(other) && IsPlain(receiver) ? Enumerate(other) : other;
    }

    private static IEnumerable<T> Enumerate<T>(IEnumerable<T> items)
    {
        foreach (var item in items)
        {
            yield return item;
        }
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
            WrappedSet<T> set when set.GetType() == typeof(WrappedSet<T>) => set.InnerSet,
            ReadOnlyWrappedSet<T> set when set.GetType() == typeof(ReadOnlyWrappedSet<T>) => set.InnerSet,
            _ => null
        };
    }
}
