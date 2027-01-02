// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// The set of allowed values for a categorical <see cref="Series{T}"/>.
/// </summary>
/// <remarks>
/// <para>
/// A set is unordered unless it is created as ordered, with
/// <see cref="CategorySet.CreateOrdered{T}(ReadOnlySpan{T})"/> or
/// <see cref="CategorySet{T}(IEnumerable{T}, bool)"/>. An ordered set keeps its categories in the order
/// given, from the lowest to the highest, and gives each a position. Adding a category to an ordered
/// set makes it the highest. An ordered set cannot hold null or a missing value.
/// </para>
/// <para>
/// A <see cref="CategorySet{T}"/> is a fully mutable <see cref="ISet{T}"/>. When a
/// set is attached to a <see cref="Series{T}"/>, the series validates its elements
/// against the set at construction and on indexer assignment, but it does
/// <b>not</b> subscribe to changes. Mutating the set after it has been attached can
/// therefore leave a series holding values that are no longer members of the set.
/// Treat a set attached to any <see cref="Series{T}"/> as effectively read-only, or
/// pass <c>copy: true</c> to <see cref="Series{T}.Slice(int, int, bool)"/> to take
/// an isolated copy.
/// </para>
/// </remarks>
[CollectionBuilder(typeof(CategorySet), nameof(CategorySet.Create))]
public sealed class CategorySet<T> : WrappedSet<T>, ICategorySet<T>
    where T : IEquatable<T>
{
    // The set that gives the positions: this set's own ordered storage, or an ordered set that it wraps.
    private readonly IReadOnlyCategorySet<T>? _positions;

    // System.Text.Json calls this and then adds the categories of a document, which can be untrusted.
    /// <summary>Creates an empty category set.</summary>
    public CategorySet() : this(0, ordered: false)
    {
    }

    // An empty set for categories from an untrusted source.
    internal CategorySet(int capacity, bool ordered)
        : this(ordered
            ? new OrderedCategories<T>(capacity, SeededEqualityComparer<T>.Instance)
            : (ISet<T>)new HashSet<T>(capacity, SeededEqualityComparer<T>.Instance))
    {
    }

    /// <summary>
    /// Creates an unordered category set seeded with the elements of <paramref name="set"/> (deduplicated).
    /// </summary>
    public CategorySet(IEnumerable<T> set) : base(set)
    {
    }

    /// <summary>
    /// Creates a category set wrapping the elements of <paramref name="set"/>. If <paramref name="set"/>
    /// is an ordered category set, of this type or another, the new set shares its order too.
    /// </summary>
    public CategorySet(ISet<T> set) : this(set, CategorySet.GetComparers(set))
    {
    }

    internal CategorySet(ISet<T> set, CategoryComparers<T> comparers) : base(set)
    {
        Comparers = comparers;
        _positions = CategorySet.GetPositions(set);
    }

    /// <summary>
    /// Creates a category set from <paramref name="categories"/>. If <paramref name="ordered"/> is
    /// <see langword="true"/>, the categories are listed from the lowest to the highest and the set
    /// keeps that order.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="categories"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The set is ordered, and a category is listed twice or is
    /// null or a missing value.</exception>
    public CategorySet(IEnumerable<T> categories, bool ordered)
        : this(ordered ? new OrderedCategories<T>(categories) : null, categories)
    {
    }

    private CategorySet(OrderedCategories<T>? order, IEnumerable<T> categories)
        : base(order ?? (ISet<T>)new HashSet<T>(categories ?? throw new ArgumentNullException(nameof(categories))))
    {
        _positions = order;
    }

    /// <inheritdoc />
    public bool IsOrdered => _positions is { IsOrdered: true };

    internal IReadOnlyCategorySet<T>? Positions => _positions;

    // Owned storage uses default equality. Wrapper constructors overwrite this even for opaque sets.
    internal CategoryComparers<T> Comparers { get; } = new(EqualityComparer<T>.Default);

    /// <inheritdoc />
    public T this[int index]
    {
        get
        {
            CategoryOrder.ThrowIfNotOrdered(this);
            return _positions![index];
        }
    }

    /// <inheritdoc />
    public int IndexOf(T category)
    {
        CategoryOrder.ThrowIfNotOrdered(this);
        return CategoryOrder.IndexOf(_positions!, category, Comparers.Equality);
    }

    /// <inheritdoc />
    public int Compare(T x, T y)
    {
        return CategoryOrder.Compare(this, x, y);
    }

    /// <summary>Returns a read-only view that shares this category set's storage.</summary>
    public new ReadOnlyCategorySet<T> AsReadOnly()
    {
        return new ReadOnlyCategorySet<T>(this, Comparers);
    }

    /// <summary>Creates a copy with its own storage, which is ordered if this set is.</summary>
    /// <exception cref="InvalidOperationException">
    /// The comparer of the copy treats two of the categories as equal, or a set of an unknown type is ordered and lists
    /// null or a missing value.
    /// </exception>
    public CategorySet<T> Copy()
    {
        return new CategorySet<T>(CategorySet.CopyStorage(this), Comparers.ForCopy());
    }

    // The base class already has these members, and they do the same. But if a trimmed program never makes a category set,
    // the trimmer can keep the interface here and remove the members from the base class. The type then fails to load.
    // The trimmer keeps members that are declared here.
    int IReadOnlyCollection<T>.Count => Count;

    bool IReadOnlySet<T>.Contains(T item)
    {
        return Contains(item);
    }

    bool IReadOnlySet<T>.IsProperSubsetOf(IEnumerable<T> other)
    {
        return IsProperSubsetOf(other);
    }

    bool IReadOnlySet<T>.IsProperSupersetOf(IEnumerable<T> other)
    {
        return IsProperSupersetOf(other);
    }

    bool IReadOnlySet<T>.IsSubsetOf(IEnumerable<T> other)
    {
        return IsSubsetOf(other);
    }

    bool IReadOnlySet<T>.IsSupersetOf(IEnumerable<T> other)
    {
        return IsSupersetOf(other);
    }

    bool IReadOnlySet<T>.Overlaps(IEnumerable<T> other)
    {
        return Overlaps(other);
    }

    bool IReadOnlySet<T>.SetEquals(IEnumerable<T> other)
    {
        return SetEquals(other);
    }
}
