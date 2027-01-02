// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Creates <see cref="ValueSet{T}"/> instances.
/// </summary>
public static class ValueSet
{
    /// <summary>
    /// Creates a <see cref="ValueSet{T}"/> with the specified elements.
    /// </summary>
    /// <typeparam name="T">The type of element stored in the set.</typeparam>
    /// <param name="items">The elements to store in the set.</param>
    /// <returns>A <see cref="ValueSet{T}"/> containing the specified items.</returns>
    public static ValueSet<T> Create<T>(ReadOnlySpan<T> items)
    {
        return new(WrappedSet.CreateHashSet(items));
    }

    internal static bool ContentEquals<T>(HashSet<T> left, HashSet<T> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count || !left.Comparer.Equals(right.Comparer))
        {
            return false;
        }

        // Comparing the backing sets lets HashSet use the same-comparer path without a temporary bitmap.
        NestingGuard.EnsureStack<T>(left.Count);
        return left.SetEquals(right);
    }

    internal static int ContentHashCode<T>(HashSet<T> items)
    {
        NestingGuard.EnsureStack<T>(items.Count);
        var hash = 0;
        var comparer = items.Comparer;
        foreach (var item in items)
        {
            // Mix each hash before addition. Order does not matter and XOR would cancel equal hashes in pairs.
            hash = unchecked(hash + HashCode.Combine(item is null ? 0 : comparer.GetHashCode(item)));
        }

        return HashCode.Combine(items.Count, hash);
    }
}
