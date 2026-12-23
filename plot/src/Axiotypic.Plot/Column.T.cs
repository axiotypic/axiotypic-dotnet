// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>
/// A figure's own copy of a list of values. Make one with a method of <see cref="Column"/>. A column never replaces a
/// value, so threads can share one. If the values are objects, the caller must not change them while the column is in use.
/// </summary>
/// <remarks>
/// A column keeps every value in its original place, including the missing ones, so the position of a value is also its
/// row in the source. Null, a floating-point NaN and the NA of a type such as <see cref="NaInt{T}"/> are missing. Two
/// columns are equal when they have the same type, name, categories and value labels, and equal values in the same rows.
/// </remarks>
/// <typeparam name="T">The type of the values. Two columns drawn together can have different types.</typeparam>
public sealed class Column<T>
    where T : notnull
{
    // Null when every value is present, which is the usual case.
    private readonly bool[]? _isMissing;

    internal Column(
        ImmutableArray<T> values,
        string? name = null,
        IReadOnlyCategorySet? categories = null,
        IReadOnlyValueLabelCollection? valueLabels = null)
    {
        Values = values;
        Name = name;
        Categories = categories;
        ValueLabels = valueLabels;
        for (var row = 0; row < values.Length; row++)
        {
            if (IsMissing(values[row]))
            {
                _isMissing ??= new bool[values.Length];
                _isMissing[row] = true;
            }
        }
    }

    /// <summary>Gets every value in source order. Check <see cref="IsValid"/> before using one.</summary>
    internal ImmutableArray<T> Values { get; }

    /// <summary>Gets the name that the source gives the values, or null when it has none.</summary>
    internal string? Name { get; }

    /// <summary>Gets the column's own copy of the categories that its source declares, or null when there are none.</summary>
    /// <remarks>
    /// It is always an <c>IReadOnlyCategorySet&lt;T&gt;</c>. The property cannot say so, because that type needs an equatable
    /// <typeparamref name="T"/> and a column does not.
    /// </remarks>
    internal IReadOnlyCategorySet? Categories { get; }

    /// <summary>Gets the column's own copy of the text to show for some values, or null when there is none.</summary>
    /// <remarks>It is always an <c>IReadOnlyValueLabelCollection&lt;T&gt;</c>. See <see cref="Categories"/>.</remarks>
    internal IReadOnlyValueLabelCollection? ValueLabels { get; }

    /// <summary>Says whether a source row has a value.</summary>
    internal bool IsValid(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Values.Length);
        return _isMissing is null || !_isMissing[row];
    }

    /// <summary>Says whether another column holds equal values in the same rows, with the same description.</summary>
    /// <remarks>
    /// The description is the name, the categories, their order and the value labels. Values are compared with their own
    /// <c>Equals</c>. Two missing values are equal.
    /// </remarks>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Column<T> other
                && Name == other.Name
                && Categories?.IsOrdered == other.Categories?.IsOrdered
                && HasSameItems(Categories, other.Categories)
                && HasSameItems(ValueLabels, other.ValueLabels)
                && HasSameValues(other));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        // Reading every value here would cost as much as a comparison.
        return HashCode.Combine(typeof(T), Name, Values.Length);
    }

    private bool HasSameValues(Column<T> other)
    {
        if (Values.Length != other.Values.Length)
        {
            return false;
        }

        for (var row = 0; row < Values.Length; row++)
        {
            var isValid = IsValid(row);
            if (isValid != other.IsValid(row)
                || (isValid && !EqualityComparer<T>.Default.Equals(Values[row], other.Values[row])))
            {
                return false;
            }
        }

        return true;
    }

    // The interfaces with a type need an equatable T, so read the items without one.
    private static bool HasSameItems(object? first, object? second)
    {
        return first is null || second is null
            ? first == second
            : ((IEnumerable)first).Cast<object>().SequenceEqual(((IEnumerable)second).Cast<object>());
    }

    private static bool IsMissing(T value)
    {
        // A series cannot hold the last two types, so Numerics does not look for their NaN.
        return CategorySet.IsMissing(value)
            || (value is BFloat16 small && BFloat16.IsNaN(small))
            || (value is NFloat native && NFloat.IsNaN(native));
    }
}
