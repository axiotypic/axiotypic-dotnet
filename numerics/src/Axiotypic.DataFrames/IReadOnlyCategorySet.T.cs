// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// A read-only set of distinct category values of type <typeparamref name="T"/>.
/// </summary>
/// <typeparam name="T">The category element type.</typeparam>
public interface IReadOnlyCategorySet<T> : IReadOnlyCategorySet, IReadOnlySet<T>
    where T : IEquatable<T>
{
    /// <summary>Gets the category at a position in the order, where 0 is the lowest.</summary>
    /// <exception cref="InvalidOperationException">The categories have no order.</exception>
    /// <exception cref="ArgumentOutOfRangeException">No category has that position.</exception>
    T this[int index]
    {
        get
        {
            CategoryOrder.ThrowIfNotOrdered(this);
            ArgumentOutOfRangeException.ThrowIfNegative(index);

            foreach (var category in this)
            {
                if (index-- == 0)
                {
                    return category;
                }
            }

            throw new ArgumentOutOfRangeException(nameof(index));
        }
    }

    /// <summary>
    /// Gets the position of a category in the order, where 0 is the lowest. The result is -1 if the
    /// value is missing or is not a category.
    /// </summary>
    /// <remarks>
    /// The default implementation uses the comparer from <see cref="ICategorySetComparerProvider{T}"/>
    /// when available, falling back to <see cref="IEquatable{T}.Equals(T)"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The categories have no order.</exception>
    int IndexOf(T category)
    {
        CategoryOrder.ThrowIfNotOrdered(this);

        if (category is null || MissingValue<T>.Is(category))
        {
            return -1;
        }

        var comparer = (this as ICategorySetComparerProvider<T>)?.Comparer;
        return CategoryOrder.FindIndex(this, category, comparer);
    }

    /// <summary>
    /// Compares two categories by their positions in the order. The result is negative if
    /// <paramref name="x"/> is the lower, zero if they are the same category, and positive if
    /// <paramref name="x"/> is the higher.
    /// </summary>
    /// <exception cref="InvalidOperationException">The categories have no order.</exception>
    /// <exception cref="ArgumentException">A value is not a category.</exception>
    int Compare(T x, T y)
    {
        return CategoryOrder.Compare(this, x, y);
    }
}
