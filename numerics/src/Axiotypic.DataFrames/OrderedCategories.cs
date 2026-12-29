// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// The storage of an ordered category set: distinct categories in the order they were added, each with a
/// position that is found without a search.
/// </summary>
/// <remarks>
/// A category is never null and never a missing value, because neither has a place in an order.
/// </remarks>
internal sealed class OrderedCategories<T> : ISet<T>, IReadOnlyCategorySet<T>, ICategorySetComparerProvider<T>
    where T : IEquatable<T>
{
    // Add refuses null, so no key is null.
#pragma warning disable CS8714 // The type cannot be used as a type parameter: nullability does not match 'notnull'.
    private readonly OrderedDictionary<T, byte> _positions;
#pragma warning restore CS8714

    internal OrderedCategories(int capacity, IEqualityComparer<T>? comparer = null)
    {
        _positions = new(capacity, comparer);
    }

    /// <exception cref="ArgumentException">A category is listed twice, or is null or a missing value.</exception>
    public OrderedCategories(IEnumerable<T> categories, IEqualityComparer<T>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(categories);
        _positions = new(comparer);

        foreach (var category in categories)
        {
            ThrowIfNotCategory(category, nameof(categories));

            if (!_positions.TryAdd(category, 0))
            {
                throw new ArgumentException(
                    $"The category {MessageText.Describe(category)} is listed twice. An order needs each category once.",
                    nameof(categories));
            }
        }
    }

    public IEqualityComparer<T> Comparer => _positions.Comparer;

    public int Count => _positions.Count;

    public bool IsEmpty => _positions.Count == 0;

    public bool IsOrdered => true;

    public bool IsReadOnly => false;

    public T this[int index] => _positions.GetAt(index).Key;

    /// <summary>Gets the position of a category, or -1 if it is not one.</summary>
    public int IndexOf(T category)
    {
        return category is null ? -1 : _positions.IndexOf(category);
    }

    /// <summary>Adds a category after the others, as the highest.</summary>
    /// <exception cref="ArgumentException">The category is null or a missing value.</exception>
    public bool Add(T item)
    {
        ThrowIfNotCategory(item, nameof(item));
        return _positions.TryAdd(item, 0);
    }

    private static void ThrowIfNotCategory(T item, string parameterName)
    {
        if (item is null)
        {
            throw new ArgumentException("A category cannot be null.", parameterName);
        }

        if (MissingValue<T>.Is(item))
        {
            throw new ArgumentException(
                "A missing value cannot be an ordered category, because it has no place in the order.", parameterName);
        }
    }

    void ICollection<T>.Add(T item)
    {
        _ = Add(item);
    }

    public bool Contains(T item)
    {
        return item is not null && _positions.ContainsKey(item);
    }

    public bool Remove(T item)
    {
        return item is not null && _positions.Remove(item);
    }

    public void Clear()
    {
        _positions.Clear();
    }

    public void CopyTo(T[] array, int arrayIndex)
    {
        _positions.Keys.CopyTo(array, arrayIndex);
    }

    public IEnumerator<T> GetEnumerator()
    {
        return _positions.Keys.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    public void UnionWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        // Check every item first, so that an error leaves the set as it was.
        var items = other.ToArray();
        ThrowIfNotCategories(items, nameof(other));
        AddAll(items);
    }

    public void ExceptWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Keep(new HashSet<T>(other, Comparer), listed: false);
    }

    public void IntersectWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Keep(new HashSet<T>(other, Comparer), listed: true);
    }

    public void SymmetricExceptWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        // A set, so that a value listed twice is not removed and then added back.
        var items = new HashSet<T>(other, Comparer);
        var added = items.Where(item => !Contains(item)).ToArray();
        ThrowIfNotCategories(added, nameof(other));
        Keep(items, listed: false);
        AddAll(added);
    }

    private static void ThrowIfNotCategories(T[] items, string parameterName)
    {
        foreach (var item in items)
        {
            ThrowIfNotCategory(item, parameterName);
        }
    }

    private void AddAll(T[] items)
    {
        foreach (var item in items)
        {
            _ = _positions.TryAdd(item, 0);
        }
    }

    // Keeps the categories that the other set lists, or those that it does not list. Each removal from the dictionary moves
    // every later category, so to remove more than a few, fill the dictionary again instead.
    private void Keep(HashSet<T> other, bool listed)
    {
        if (!listed && other.Count <= 8)
        {
            foreach (var item in other)
            {
                _ = Remove(item);
            }

            return;
        }

        var kept = _positions.Keys.Where(category => other.Contains(category) == listed).ToArray();
        if (kept.Length < _positions.Count)
        {
            _positions.Clear();
            AddAll(kept);
        }
    }

    public bool IsSubsetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return ContainsAllOfThis(new HashSet<T>(other, Comparer));
    }

    public bool IsProperSubsetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var set = new HashSet<T>(other, Comparer);
        return set.Count > Count && ContainsAllOfThis(set);
    }

    public bool IsSupersetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        foreach (var item in other)
        {
            if (!Contains(item))
            {
                return false;
            }
        }

        return true;
    }

    public bool IsProperSupersetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var set = new HashSet<T>(other, Comparer);
        return set.Count < Count && IsSupersetOf(set);
    }

    public bool Overlaps(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        foreach (var item in other)
        {
            if (Contains(item))
            {
                return true;
            }
        }

        return false;
    }

    public bool SetEquals(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var set = new HashSet<T>(other, Comparer);
        return set.Count == Count && IsSupersetOf(set);
    }

    private bool ContainsAllOfThis(HashSet<T> set)
    {
        foreach (var category in _positions.Keys)
        {
            if (!set.Contains(category))
            {
                return false;
            }
        }

        return true;
    }
}
