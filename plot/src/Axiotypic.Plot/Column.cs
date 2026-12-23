// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Makes columns from the caller's data.</summary>
/// <remarks>
/// Every method copies the values except <see cref="Share"/>. A later change to a copied source does not change the
/// column.
/// </remarks>
public static class Column
{
    /// <summary>Copies an array.</summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    public static Column<T> Copy<T>(T[] values)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(values);
        return new([.. values]);
    }

    /// <summary>Copies a span, such as part of an array.</summary>
    /// <typeparam name="T">The type of the values.</typeparam>
    public static Column<T> Copy<T>(ReadOnlySpan<T> values)
        where T : notnull
    {
        return new([.. values]);
    }

    /// <summary>Keeps the storage of an immutable array, with no copy.</summary>
    /// <remarks>
    /// To avoid copying a large array, wrap it with
    /// <see cref="System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray{T}(T[])"/> and never write
    /// to it again. The column does not notice a later change, so its values and its missing rows could then disagree.
    /// </remarks>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <exception cref="ArgumentException"><paramref name="values"/> is a default value with no array.</exception>
    public static Column<T> Share<T>(ImmutableArray<T> values)
        where T : notnull
    {
        return values.IsDefault
            ? throw new ArgumentException("Create the immutable array before you share it.", nameof(values))
            : new(values);
    }

    /// <summary>Copies the values of a series, with its categories, their order and its value labels.</summary>
    /// <remarks>This does not copy the name.</remarks>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    public static Column<T> FromSeries<T>(IReadOnlySeries<T> values)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        return new(
            [.. values.AsReadOnlySpan()],
            values.IsCategorical ? ReadOnlyCategorySet.Create((IReadOnlyCategorySet<T>)values.Categories).Copy() : null,
            values.HasValueLabels ? new ReadOnlyValueLabelCollection<T>(values.ValueLabels) : null);
    }
}
