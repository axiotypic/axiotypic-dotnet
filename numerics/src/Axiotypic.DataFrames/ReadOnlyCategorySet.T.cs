// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Collections.Generic;

namespace Axiotypic.DataFrames;

/// <summary>
/// A read-only set of allowed values for a categorical
/// <see cref="ReadOnlySeries{T}"/>. The underlying storage is shared with the
/// supplied <see cref="IReadOnlySet{T}"/>, so callers must ensure that source
/// is not mutated while the read-only view is in use.
/// </summary>
/// <remarks>
/// A view over an ordered category set is ordered too. See <see cref="CategorySet{T}"/> for what an
/// order gives.
/// </remarks>
/// <typeparam name="T">The category value type.</typeparam>
[CollectionBuilder(typeof(ReadOnlyCategorySet), nameof(ReadOnlyCategorySet.Create))]
public sealed class ReadOnlyCategorySet<T> : ReadOnlyWrappedSet<T>, IReadOnlyCategorySet<T>
    where T : IEquatable<T>
{
    /// <summary>The shared empty read-only category set.</summary>
    public static new readonly ReadOnlyCategorySet<T> Empty = new(new HashSet<T>());

    // The set that gives the positions: this set's own ordered storage, or an ordered set that it wraps.
    private readonly IReadOnlyCategorySet<T>? _positions;

    // Owned storage uses default equality. Wrapper constructors overwrite this even for opaque sets.
    internal CategoryComparers<T> Comparers { get; } = new(EqualityComparer<T>.Default);

    /// <summary>Creates an empty read-only category set.</summary>
    public ReadOnlyCategorySet()
    {
    }

    /// <summary>Creates an unordered read-only category set seeded from <paramref name="set"/>.</summary>
    public ReadOnlyCategorySet(IEnumerable<T> set) : base(set)
    {
    }

    /// <summary>
    /// Creates a read-only view over <paramref name="set"/>. If <paramref name="set"/> is an ordered
    /// category set, of this library or another, the view is ordered too.
    /// </summary>
    public ReadOnlyCategorySet(IReadOnlySet<T> set) : this(set, CategorySet.GetComparers(set))
    {
    }

    internal ReadOnlyCategorySet(IReadOnlySet<T> set, CategoryComparers<T> comparers) : base(set)
    {
        Comparers = comparers;
        _positions = CategorySet.GetPositions(set);
    }

    /// <summary>
    /// Creates a read-only category set from <paramref name="categories"/>. If <paramref name="ordered"/>
    /// is <see langword="true"/>, the categories are listed from the lowest to the highest and the set
    /// keeps that order.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="categories"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The set is ordered, and a category is listed twice or is
    /// null or a missing value.</exception>
    public ReadOnlyCategorySet(IEnumerable<T> categories, bool ordered)
        : this(ordered ? new OrderedCategories<T>(categories) : null, categories)
    {
    }

    private ReadOnlyCategorySet(OrderedCategories<T>? order, IEnumerable<T> categories)
        : base(order ?? (IReadOnlySet<T>)new HashSet<T>(
            categories ?? throw new ArgumentNullException(nameof(categories))))
    {
        _positions = order;
    }

    /// <inheritdoc />
    public bool IsOrdered => _positions is { IsOrdered: true };

    internal IReadOnlyCategorySet<T>? Positions => _positions;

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

    /// <summary>
    /// Creates a mutable <see cref="CategorySet{T}"/> by copying this read-only instance. The copy is
    /// ordered if this set is.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The comparer of the copy treats two of the categories as equal, or a set of an unknown type is ordered and lists
    /// null or a missing value.
    /// </exception>
    public CategorySet<T> ToCategorySet()
    {
        return new CategorySet<T>(CategorySet.CopyStorage(this), Comparers.ForCopy());
    }

    /// <summary>Creates a copy with its own storage, which is ordered if this set is.</summary>
    /// <exception cref="InvalidOperationException">
    /// The comparer of the copy treats two of the categories as equal, or a set of an unknown type is ordered and lists
    /// null or a missing value.
    /// </exception>
    public ReadOnlyCategorySet<T> Copy()
    {
        return new ReadOnlyCategorySet<T>((IReadOnlySet<T>)CategorySet.CopyStorage(this), Comparers.ForCopy());
    }
}
