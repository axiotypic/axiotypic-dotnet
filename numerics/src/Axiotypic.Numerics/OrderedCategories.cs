// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Numerics;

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
        foreach (var item in ReadCategories(other))
        {
            _ = _positions.TryAdd(item, 0);
        }
    }

    public void ExceptWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        // A copy, because the other collection can be a view of this one, which a removal would change
        // while it is read.
        foreach (var item in other.ToArray())
        {
            _ = Remove(item);
        }
    }

    public void IntersectWith(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);

        var keep = new HashSet<T>(other, Comparer);

        // From the end, so that a removal does not move a position still to be read.
        for (var i = _positions.Count - 1; i >= 0; i--)
        {
            if (!keep.Contains(this[i]))
            {
                _positions.RemoveAt(i);
            }
        }
    }

    public void SymmetricExceptWith(IEnumerable<T> other)
    {
        // A set, so that a value listed twice is not removed and then added back.
        foreach (var item in new HashSet<T>(ReadCategories(other), Comparer))
        {
            if (!_positions.Remove(item))
            {
                _positions.Add(item, 0);
            }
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

    // Reads and checks everything before the caller changes this set. A refused category then changes nothing, and the
    // other collection can be a query over this set.
    private static T[] ReadCategories(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var categories = other.ToArray();

        foreach (var category in categories)
        {
            ThrowIfNotCategory(category, nameof(other));
        }

        return categories;
    }

    private static void ThrowIfNotCategory(T category, string parameterName)
    {
        if (category is null)
        {
            throw new ArgumentException("A category cannot be null.", parameterName);
        }

        if (MissingValue<T>.Is(category))
        {
            throw new ArgumentException(
                "A missing value cannot be an ordered category, because it has no place in the order.", parameterName);
        }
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
