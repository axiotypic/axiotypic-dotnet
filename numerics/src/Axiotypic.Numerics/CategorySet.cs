// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Axiotypic.Collections.Generic;

namespace Axiotypic.Numerics;

internal readonly record struct CategoryComparers<T>(
    IEqualityComparer<T>? Equality = null, IComparer<T>? Sort = null, bool IsExplicit = false)
    where T : IEquatable<T>
{
    // The most categories that a lookup may have to compare because their default hashes were chosen to be the same.
    private const int MaxDefaultHashes = 100;

    // An empty set may still determine how future additions are compared or sorted.
    public bool PreserveWhenEmpty => IsExplicit || Sort is not null
        || (Equality is not (null or SeededEqualityComparer<T>) && Equality != EqualityComparer<T>.Default);

    /// <summary>Gets the rules of a copy, which uses default equality if the rules of its source are not known.</summary>
    public CategoryComparers<T> ForCopy()
    {
        return Equality is null && Sort is null ? new CategoryComparers<T>(EqualityComparer<T>.Default) : this;
    }

    /// <summary>
    /// Gets the comparer for a table of <paramref name="count"/> categories that will not grow. For a small table this is
    /// the default hash in place of one with random keys, because it is faster.
    /// </summary>
    public IEqualityComparer<T>? GetTableEquality(int count)
    {
        return Equality is SeededEqualityComparer<T> && count <= MaxDefaultHashes ? null : Equality;
    }
}

/// <summary>Static factories for <see cref="CategorySet{T}"/>.</summary>
public static class CategorySet
{
    /// <summary>Identifies a null, NA or floating-point NaN category before comparing keys.</summary>
    public static bool IsMissing<T>(T value) => value is null || MissingValue<T>.Is(value);

    // A wrapper can retain the backing set's equality even when it is copied or wrapped again.
    internal static CategoryComparers<T> GetComparers<T>(IEnumerable<T> set)
        where T : IEquatable<T>
    {
        return set switch
        {
            CategorySet<T> categories => categories.Comparers,
            ReadOnlyCategorySet<T> categories => categories.Comparers,
            ICategorySetComparerProvider<T> provider => new(provider.Comparer, IsExplicit: true),
            // Subclasses can implement ISet membership independently of the base comparer.
            HashSet<T> hashSet when set.GetType() == typeof(HashSet<T>) => new(hashSet.Comparer),
            SortedSet<T> sorted when set.GetType() == typeof(SortedSet<T>) => new(Sort: sorted.Comparer),
            FrozenSet<T> frozen => new(frozen.Comparer),
            ImmutableHashSet<T> hashSet => new(hashSet.KeyComparer),
            ImmutableSortedSet<T> sorted => new(Sort: sorted.KeyComparer),
            _ => default,
        };
    }

    /// <summary>Gets the set that gives positions to a wrapper of <paramref name="set"/>, if it has any.</summary>
    internal static IReadOnlyCategorySet<T>? GetPositions<T>(IEnumerable<T> set)
        where T : IEquatable<T>
    {
        return set switch
        {
            CategorySet<T> categories => categories.Positions,
            ReadOnlyCategorySet<T> categories => categories.Positions,
            IReadOnlyCategorySet<T> categories => categories,
            _ => null,
        };
    }

    // Each storage type implements both ISet<T> and IReadOnlySet<T>.
    internal static ISet<T> CopyStorage<T>(IReadOnlyCategorySet<T> source)
        where T : IEquatable<T>
    {
        var (equality, sort, isExplicit) = GetComparers(source);
        if (source.IsOrdered)
        {
            var ordered = new OrderedCategories<T>(source.Count, equality);
            foreach (var category in source)
            {
                if (IsMissing(category))
                {
                    throw new InvalidOperationException(
                        "The ordered set lists null or a missing value, which has no place in an order.");
                }

                if (!ordered.Add(category))
                {
                    throw MergedCategories();
                }
            }

            return ordered;
        }

        if (sort is not null)
        {
            return new SortedSet<T>(source, sort);
        }

        var copy = new HashSet<T>(source, equality);
        if (isExplicit && copy.Count != source.Count)
        {
            throw MergedCategories();
        }

        return copy;

        static InvalidOperationException MergedCategories()
        {
            return new InvalidOperationException("The comparer of the copy treats two of the categories as equal.");
        }
    }

    /// <summary>Creates a category set wrapping <paramref name="set"/>.</summary>
    public static CategorySet<T> Create<T>(ISet<T> set)
        where T : IEquatable<T>
    {
        return new CategorySet<T>(set);
    }

    /// <summary>
    /// Wraps <paramref name="set"/> and uses <paramref name="comparer"/> for counting and copying categories.
    /// </summary>
    /// <remarks>
    /// Use this overload when the set cannot implement <see cref="ICategorySetComparerProvider{T}"/>.
    /// The comparer must match the set's membership rules and remain valid when its contents change.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The set or comparer is null.</exception>
    public static CategorySet<T> Create<T>(ISet<T> set, IEqualityComparer<T> comparer)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(comparer);
        return new CategorySet<T>(set, new CategoryComparers<T>(comparer, IsExplicit: true));
    }

    /// <summary>
    /// Creates a set with one of each category in <paramref name="span"/>. Collection expressions call this method.
    /// </summary>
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
        : base(order ?? (ISet<T>)new HashSet<T>(categories))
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
        return new ReadOnlyCategorySet<T>(this);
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
}
