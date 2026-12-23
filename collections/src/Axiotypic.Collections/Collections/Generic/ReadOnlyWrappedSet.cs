// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Provides factory methods for creating <see cref="ReadOnlyWrappedSet{T}"/> instances.
/// </summary>
public static class ReadOnlyWrappedSet
{
    /// <summary>
    /// Creates a <see cref="ReadOnlyWrappedSet{T}"/> wrapping the specified set.
    /// </summary>
    public static ReadOnlyWrappedSet<T> Create<T>(IReadOnlySet<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);

        return new ReadOnlyWrappedSet<T>(set);
    }

    /// <summary>
    /// Creates a <see cref="ReadOnlyWrappedSet{T}"/> containing the distinct elements of the specified span.
    /// </summary>
    public static ReadOnlyWrappedSet<T> Create<T>(ReadOnlySpan<T> span)
    {
        return span.IsEmpty ? ReadOnlyWrappedSet<T>.Empty : new(Set.CreateHashSet(span));
    }
}

/// <summary>
/// A read-only wrapper around an <see cref="IReadOnlySet{T}"/>.
/// </summary>
/// <typeparam name="T">The type of element stored in the set.</typeparam>
[CollectionBuilder(typeof(ReadOnlyWrappedSet), nameof(ReadOnlyWrappedSet.Create))]
public class ReadOnlyWrappedSet<T> : IReadOnlySet<T>
{
    /// <summary>
    /// An empty <see cref="ReadOnlyWrappedSet{T}"/>.
    /// </summary>
    public static readonly ReadOnlyWrappedSet<T> Empty = new(new HashSet<T>());

    private readonly IReadOnlySet<T> _inner;

    internal IReadOnlySet<T> InnerSet => _inner;

    /// <summary>
    /// Initializes a new, empty <see cref="ReadOnlyWrappedSet{T}"/>.
    /// </summary>
    public ReadOnlyWrappedSet()
    {
        _inner = Empty;
    }

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyWrappedSet{T}"/> containing the distinct elements of <paramref name="set"/>.
    /// </summary>
    /// <remarks>
    /// The new set uses the default comparer. An argument whose declared type implements <see cref="IReadOnlySet{T}"/>
    /// selects the constructor that wraps it instead.
    /// </remarks>
    public ReadOnlyWrappedSet(IEnumerable<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);

        if (set is IReadOnlyCollection<T> col)
        {
            if (col.Count > 0)
            {
                _inner = new HashSet<T>(BackingSet.Unwrap(set));
            }
            else
            {
                _inner = Empty;
            }
        }
        else
        {
            _inner = new HashSet<T>(set);
        }
    }

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyWrappedSet{T}"/> wrapping the specified read-only set.
    /// </summary>
    /// <remarks>The new set shows later changes to <paramref name="set"/>.</remarks>
    public ReadOnlyWrappedSet(IReadOnlySet<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        _inner = set;
    }

    /// <summary>
    /// Gets a value indicating whether the set is empty.
    /// </summary>
    public bool IsEmpty => _inner.Count == 0;

    /// <inheritdoc/>
    public int Count => _inner.Count;

    /// <inheritdoc/>
    public bool Contains(T item)
    {
        return _inner.Contains(item);
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        return _inner.GetEnumerator();
    }

    /// <inheritdoc/>
    public bool IsProperSubsetOf(IEnumerable<T> other)
    {
        return _inner.IsProperSubsetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool IsProperSupersetOf(IEnumerable<T> other)
    {
        return _inner.IsProperSupersetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool IsSubsetOf(IEnumerable<T> other)
    {
        return _inner.IsSubsetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool IsSupersetOf(IEnumerable<T> other)
    {
        return _inner.IsSupersetOf(BackingSet.UnwrapFor(_inner, other));
    }

    /// <inheritdoc/>
    public bool Overlaps(IEnumerable<T> other)
    {
        return _inner.Overlaps(other);
    }

    /// <inheritdoc/>
    public bool SetEquals(IEnumerable<T> other)
    {
        return _inner.SetEquals(BackingSet.UnwrapFor(_inner, other));
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
