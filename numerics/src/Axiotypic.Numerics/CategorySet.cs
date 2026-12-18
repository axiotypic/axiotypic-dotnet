// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Collections.Generic;

namespace Axiotypic.Numerics;

/// <summary>Static factories for <see cref="CategorySet{T}"/>.</summary>
public static class CategorySet
{
    /// <summary>Creates a category set wrapping <paramref name="set"/>.</summary>
    public static CategorySet<T> Create<T>(ISet<T> set)
        where T : IEquatable<T>
    {
        return new CategorySet<T>(set);
    }

    /// <summary>Collection-initializer-friendly factory; copies <paramref name="span"/> into a fresh array.</summary>
    public static CategorySet<T> Create<T>(ReadOnlySpan<T> span)
        where T : IEquatable<T>
    {
        return new CategorySet<T>(span.ToArray());
    }

    /// <summary>
    /// Creates an ordered category set from the categories, listed from the lowest to the highest.
    /// </summary>
    /// <exception cref="ArgumentException">A category is listed twice, or is null or a missing value.</exception>
    public static CategorySet<T> CreateOrdered<T>(params ReadOnlySpan<T> categories)
        where T : IEquatable<T>
    {
        return new CategorySet<T>(categories.ToArray(), ordered: true);
    }
}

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
public sealed class CategorySet<T> : Set<T>, ICategorySet<T>
    where T : IEquatable<T>
{
    private readonly OrderedCategories<T>? _order;

    /// <summary>Creates an empty category set.</summary>
    public CategorySet()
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
    /// is an ordered category set, the new set shares its order too.
    /// </summary>
    public CategorySet(ISet<T> set) : base(set)
    {
        _order = (set as CategorySet<T>)?._order;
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
        : base(order ?? (ISet<T>)new HashSet<T>(categories))
    {
        _order = order;
    }

    /// <inheritdoc />
    public bool IsOrdered => _order is not null;

    internal OrderedCategories<T>? Order => _order;

    /// <inheritdoc />
    public T this[int index]
    {
        get
        {
            CategoryOrder.ThrowIfNotOrdered(this);
            return _order![index];
        }
    }

    /// <inheritdoc />
    public int IndexOf(T category)
    {
        CategoryOrder.ThrowIfNotOrdered(this);
        return _order!.IndexOf(category);
    }

    /// <inheritdoc />
    public int Compare(T x, T y)
    {
        return CategoryOrder.Compare(this, x, y);
    }

    /// <summary>Returns a read-only view that shares this category set's storage.</summary>
    public new ReadOnlyCategorySet<T> AsReadOnly()
    {
        return new ReadOnlyCategorySet<T>(this);
    }

    /// <summary>Creates a copy with its own storage, which is ordered if this set is.</summary>
    public CategorySet<T> Copy()
    {
        return new CategorySet<T>((IEnumerable<T>)this, IsOrdered);
    }
}
