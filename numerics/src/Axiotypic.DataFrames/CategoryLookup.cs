// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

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
            new CategoryComparers<T>(comparer ?? SeededEqualityComparer<T>.Instance ?? EqualityComparer<T>.Default),
            keys.ToArray())
    {
    }

    /// <summary>
    /// Copies the categories and equality rules of a set. List every category once in <paramref name="keys"/>.
    /// For an ordered set, use the order in which the set enumerates its categories.
    /// </summary>
    /// <remarks>
    /// The rules of a set of an unknown type are not known. Wrap such a set with
    /// <see cref="ReadOnlyCategorySet.Create{T}(IReadOnlySet{T}, IEqualityComparer{T})"/> and a comparer that matches it.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The set is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The rules of the set are not known, the set lists a missing category, or the
    /// keys do not match the categories and their order.</exception>
    public CategoryLookup(IReadOnlyCategorySet<T> categories, ReadOnlySpan<T> keys)
        : this(CheckCategories(categories, keys), keys.ToArray(), categories)
    {
    }

    private static CategoryComparers<T> CheckCategories(IReadOnlyCategorySet<T> categories, ReadOnlySpan<T> keys)
    {
        ArgumentNullException.ThrowIfNull(categories);
        var comparers = CategorySet.GetComparers(categories);
        if (comparers.Equality is null && comparers.Sort is null)
        {
            throw new ArgumentException("Supply an explicit comparer for this category set.", nameof(categories));
        }

        foreach (var key in categories)
        {
            if (CategorySet.IsMissing(key))
            {
                throw new ArgumentException("A lookup cannot include a missing category.", nameof(categories));
            }
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(keys.Length, categories.Count, nameof(keys));
        return comparers;
    }

    // Takes ownership of keys. Each caller has already made a private copy.
    private CategoryLookup(CategoryComparers<T> comparers, T[] keys, IReadOnlyCategorySet<T>? categories = null)
    {
        _comparers = comparers;
        _positions = comparers.Sort is null
            ? new Dictionary<T, int>(keys.Length, comparers.GetTableEquality(keys.Length))
            : new SortedDictionary<T, int>(comparers.Sort);
        for (var i = 0; i < keys.Length; i++)
        {
            if (CategorySet.IsMissing(keys[i]) || !_positions.TryAdd(keys[i], i))
            {
                throw new ArgumentException("Keys must be present and distinct.", nameof(keys));
            }
        }

        if (categories is not null)
        {
            // An ordered set lists keys by position. Its default IndexOf would rescan the set for each key.
            var seen = categories.IsOrdered ? null : new bool[keys.Length];
            var position = 0;
            foreach (var key in categories)
            {
                var index = IndexOf(key);
                if (index < 0 || (seen is null ? index != position : seen[index]))
                {
                    throw new ArgumentException("Keys must match the categories and any declared order.", nameof(keys));
                }

                // Preserve the source spelling even if a supplied key is an equivalent alias.
                keys[index] = key;
                if (seen is not null)
                {
                    seen[index] = true;
                }

                position++;
            }
        }

        // The snapshot belongs to the lookup. A read-only wrapper exposes it through ICollection.SyncRoot.
        Keys = ImmutableCollectionsMarshal.AsImmutableArray(keys);
    }

    /// <summary>Gets the equality or sort order that decides which keys match.</summary>
    internal CategoryComparers<T> Comparers => _comparers;

    /// <summary>Gets the original keys in position order.</summary>
    public IReadOnlyList<T> Keys { get; }

    /// <summary>Appends distinct new keys in first occurrence order, retaining the original positions and equality rules.</summary>
    /// <remarks>The original lookup is unchanged. If it already contains every key, the method returns it.</remarks>
    /// <exception cref="ArgumentException">A key is missing.</exception>
    public CategoryLookup<T> Extend(ReadOnlySpan<T> values)
    {
        ISet<T>? seen = null;
        List<T>? extra = null;
        foreach (var key in values)
        {
            if (CategorySet.IsMissing(key))
            {
                throw new ArgumentException("A lookup cannot include a missing category.", nameof(values));
            }

            if (_positions.ContainsKey(key))
            {
                continue;
            }

            seen ??= _comparers.Sort is null ? new HashSet<T>(_comparers.Equality) : new SortedSet<T>(_comparers.Sort);
            if (seen.Add(key))
            {
                (extra ??= []).Add(key);
            }
        }

        return extra is null ? this : new CategoryLookup<T>(_comparers, [.. Keys, .. extra]);
    }

    /// <summary>Returns the key position, or -1 for a missing or unrecognized key.</summary>
    public int IndexOf(T key) =>
        !CategorySet.IsMissing(key) && _positions.TryGetValue(key, out var position) ? position : -1;
}
