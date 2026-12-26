// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

/// <summary>Maps nonmissing keys to stable zero-based positions in a chosen order.</summary>
/// <remarks>
/// Owns the key sequence and index independently of the source. Keys and their comparer must retain
/// their equality and ordering behavior for the lifetime of the lookup.
/// </remarks>
public sealed class CategoryLookup<T> where T : notnull, IEquatable<T>
{
    private readonly IDictionary<T, int> _positions;
    private readonly CategoryComparers<T> _comparers;

    /// <summary>Copies the keys in their order.</summary>
    /// <exception cref="ArgumentException">A key is missing, or equals another.</exception>
    public CategoryLookup(ReadOnlySpan<T> keys, IEqualityComparer<T>? comparer = null)
        : this(
            keys,
            new CategoryComparers<T>(comparer ?? SeededEqualityComparer<T>.Instance ?? EqualityComparer<T>.Default),
            null)
    {
    }

    /// <summary>
    /// Copies the categories and equality rules of a set. The keys list every category once, in the order wanted. For an
    /// ordered set that must be its own order.
    /// </summary>
    /// <remarks>
    /// The rules of a set of an unknown type are not known. Wrap such a set with
    /// <see cref="ReadOnlyCategorySet.Create{T}(IReadOnlySet{T}, IEqualityComparer{T})"/> and a comparer that matches it.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The set is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The rules of the set are not known, the set lists a missing category, or the
    /// keys do not match the categories and their order.</exception>
    public CategoryLookup(IReadOnlyCategorySet<T> categories, ReadOnlySpan<T> keys)
        : this(keys, CategorySet.GetComparers(categories ?? throw new ArgumentNullException(nameof(categories))), categories)
    {
    }

    private CategoryLookup(ReadOnlySpan<T> keys, CategoryComparers<T> comparers, IReadOnlyCategorySet<T>? categories)
    {
        if (comparers.Equality is null && comparers.Sort is null)
        {
            throw new ArgumentException("Supply an explicit comparer for this category set.", nameof(categories));
        }

        if (categories is not null)
        {
            foreach (var key in categories)
            {
                if (CategorySet.IsMissing(key))
                {
                    throw new ArgumentException("A lookup cannot include a missing category.", nameof(categories));
                }
            }
        }

        _comparers = comparers;
        _positions = comparers.Sort is null
            ? new Dictionary<T, int>(keys.Length, comparers.GetTableEquality(keys.Length))
            : new SortedDictionary<T, int>(comparers.Sort);
        var snapshot = keys.ToArray();
        for (var i = 0; i < snapshot.Length; i++)
        {
            if (CategorySet.IsMissing(snapshot[i]) || !_positions.TryAdd(snapshot[i], i))
            {
                throw new ArgumentException("Keys must be present and distinct.", nameof(keys));
            }
        }

        if (categories is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(keys.Length, categories.Count, nameof(keys));
            var seen = new bool[keys.Length];
            foreach (var key in categories)
            {
                var index = IndexOf(key);
                if (index < 0 || seen[index] || (categories.IsOrdered && categories.IndexOf(key) != index))
                {
                    throw new ArgumentException("Keys must match the categories and any declared order.", nameof(keys));
                }

                // Preserve the source spelling even if a supplied key is an equivalent alias.
                snapshot[index] = key;
                seen[index] = true;
            }
        }

        // The snapshot belongs to the lookup. A read-only wrapper exposes it through ICollection.SyncRoot.
        Keys = ImmutableCollectionsMarshal.AsImmutableArray(snapshot);
    }

    /// <summary>Gets the equality or sort order that decides which keys match.</summary>
    internal CategoryComparers<T> Comparers => _comparers;

    /// <summary>Gets the original keys in position order.</summary>
    public IReadOnlyList<T> Keys { get; }

    /// <summary>Appends distinct new keys in first occurrence order, retaining the original positions and equality rules.</summary>
    /// <remarks>The original lookup is unchanged.</remarks>
    /// <exception cref="ArgumentException">A key is missing.</exception>
    public CategoryLookup<T> Extend(ReadOnlySpan<T> values)
    {
        ISet<T> seen = _comparers.Sort is null ? new HashSet<T>(_comparers.Equality) : new SortedSet<T>(_comparers.Sort);
        var extra = new List<T>();
        foreach (var key in values)
        {
            if (CategorySet.IsMissing(key))
            {
                throw new ArgumentException("A lookup cannot include a missing category.", nameof(values));
            }

            if (!_positions.ContainsKey(key) && seen.Add(key))
            {
                extra.Add(key);
            }
        }

        return extra.Count == 0 ? this : new CategoryLookup<T>([.. Keys, .. extra], _comparers, null);
    }

    /// <summary>Returns the key position, or -1 for a missing or unrecognized key.</summary>
    public int IndexOf(T key) =>
        !CategorySet.IsMissing(key) && _positions.TryGetValue(key, out var position) ? position : -1;
}
