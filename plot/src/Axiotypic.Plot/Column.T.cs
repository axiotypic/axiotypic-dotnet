// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>
/// A figure's own copy of a list of values. Make one with a method of <see cref="Column"/>. A column never replaces a
/// value, so threads can share one. If the values are objects, the caller must not change them while the column is in use.
/// </summary>
/// <remarks>
/// A column keeps every value in its original place, including the missing ones, so the position of a value is also its
/// row in the source. Null, a floating-point NaN, the NA of a type such as <see cref="NaInt{T}"/> and a value that the source
/// marks as not present are all missing, and a figure treats them alike. Two columns are equal when they have the same type,
/// name, categories and value labels, and equal values in the same rows and categories.
/// </remarks>
/// <typeparam name="T">The type of the values. Two columns drawn together can have different types.</typeparam>
public sealed class Column<T>
    where T : notnull
{
    // The rows, besides the first, that the hash reads.
    private const int HashedSteps = 8;

    // Null when every value is present, which is the usual case. It holds the values that the source marks as missing as well
    // as those that are missing in themselves.
    private readonly bool[]? _isMissing;

    // Gives the position of a value's category among those that are not missing. Null when there are no categories.
    private readonly Func<T, int>? _categoryOf;

    internal Column(
        ImmutableArray<T> values,
        string? name = null,
        IReadOnlyCategorySet? categories = null,
        Func<T, int>? categoryOf = null,
        IReadOnlyValueLabelCollection? valueLabels = null,
        ReadOnlySpan<bool> present = default)
    {
        Values = values;
        Name = name;
        Categories = categories;
        _categoryOf = categoryOf;
        ValueLabels = valueLabels;
        for (var row = 0; row < values.Length; row++)
        {
            if ((!present.IsEmpty && !present[row]) || IsMissing(values[row]))
            {
                _isMissing ??= new bool[values.Length];
                _isMissing[row] = true;
            }
        }
    }

    /// <summary>Gets every value in source order. Check <see cref="IsValid"/> before using one.</summary>
    internal ImmutableArray<T> Values { get; }

    internal bool HasMissing => _isMissing is not null;

    /// <summary>Gets the name that the source gives the values, or null when it has none.</summary>
    /// <remarks>An axis without a title can take this name. Only a source with names, such as a series, gives one.</remarks>
    public string? Name { get; }

    /// <summary>Gets the number of rows, including those with a missing value.</summary>
    public int Length => Values.Length;

    /// <summary>Gets the column's own copy of the categories that its source declares, or null when there are none.</summary>
    /// <remarks>
    /// It is always an <c>IReadOnlyCategorySet&lt;T&gt;</c>. The property cannot say so, because that type needs an equatable
    /// <typeparamref name="T"/> and a column does not.
    /// </remarks>
    internal IReadOnlyCategorySet? Categories { get; }

    /// <summary>Gets the column's own copy of the text to show for some values, or null when there is none.</summary>
    /// <remarks>It is always an <c>IReadOnlyValueLabelCollection&lt;T&gt;</c>. See <see cref="Categories"/>.</remarks>
    internal IReadOnlyValueLabelCollection? ValueLabels { get; }

    /// <summary>Finds the position of a key among the declared, nonmissing categories.</summary>
    internal int CategoryIndex(T value) => _categoryOf!(value);

    /// <summary>Gets the source's own text for a value, which is null if it has none.</summary>
    internal Func<T, string?>? LabelOf { get; init; }

    /// <summary>Gets the declared category of a value, or null when the source declares none.</summary>
    /// <remarks>It returns a value outside the categories unchanged.</remarks>
    internal Func<T, T>? CategoryOf { get; init; }

    /// <summary>Gives the text that a figure shows for a value of a category.</summary>
    /// <remarks>Equal columns give the same text for the same row if the values are numbers.</remarks>
    internal string Label(T value)
    {
        if (CategoryOf is null)
        {
            return LabelOf?.Invoke(value) ?? CategoryText.Infer(value);
        }

        // A row can spell its category another way, such as 1.00 for 1.0. The axis shows the declared one.
        var category = CategoryOf(value);
        return LabelOf?.Invoke(category) ?? CategoryText.Declare(category);
    }

    /// <summary>Gives the text of a category and where it comes from.</summary>
    internal CategoryLabel DescribeLabel(T category) =>
        LabelOf?.Invoke(category) is { } label ? new(ValueLabel: label)
        : CategoryOf is null ? new(Inferred: CategoryText.Infer(category))
        : new(Declared: CategoryText.Declare(category), DeclaredNumber: CategoryText.Infer(category));

    /// <summary>Makes a column of other values that keeps only the labels of this one.</summary>
    /// <param name="values">The values.</param>
    /// <param name="present">A flag for each value, or none when only a value such as NaN can be missing.</param>
    internal Column<T> WithValues(ImmutableArray<T> values, ReadOnlySpan<bool> present = default) =>
        new(values, present: present) { LabelOf = LabelOf, CategoryOf = CategoryOf };

    /// <summary>Says whether a row has a value. It is false for every kind of missing value that the column can hold.</summary>
    /// <param name="row">The row in the source, from 0 up to but not including <see cref="Length"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is negative, or not less than <see cref="Length"/>.</exception>
    public bool IsValid(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Values.Length);
        return _isMissing is null || !_isMissing[row];
    }

    /// <summary>Says whether another column holds equal values in the same rows, with the same description.</summary>
    /// <remarks>
    /// The description is the name, the categories, their order and the value labels. Values are compared with their own
    /// <c>Equals</c>. A DateTime must also have the same kind, and a DateTimeOffset the same offset.
    /// If there are categories, equal values must also belong to the same one, because a category set can
    /// tell equal values apart, such as 0.0 and -0.0. For the same reason, equal categories must also have the same text.
    /// Two missing values are equal.
    /// </remarks>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Column<T> other
                && Name == other.Name
                && Categories?.IsOrdered == other.Categories?.IsOrdered
                && HasSameCategories(other)
                && HasSameItems(ValueLabels, other.ValueLabels)
                && HasSameValues(other));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(typeof(T));
        hash.Add(Name);
        hash.Add(Values.Length);

        // Reading every value would cost as much as a comparison. A few rows, with the first and the last, are enough to
        // tell apart most figures that a program updates.
        for (var step = 0; step <= HashedSteps && Values.Length > 0; step++)
        {
            var row = (int)((long)(Values.Length - 1) * step / HashedSteps);
            hash.Add(IsValid(row) ? ValueHash(Values[row]) : 0);
        }

        return hash.ToHashCode();
    }

    // Two equal values can be different categories, such as 0.0 and -0.0. The comparer that tells them apart belongs to one
    // set, and another set can have another comparer. So compare the text that a figure shows, which needs no comparer.
    private bool HasSameCategories(Column<T> other)
    {
        return HasSameItems(Categories, other.Categories)
            && (Categories is null || Texts(Categories).SequenceEqual(Texts(other.Categories!)));

        static IEnumerable<string?> Texts(IReadOnlyCategorySet categories)
        {
            return ((IEnumerable)categories).Cast<object?>().Select(CategoryText.Declare);
        }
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
                || (isValid && !SameValue(Values[row], other.Values[row]))
                || (isValid && _categoryOf?.Invoke(Values[row]) != other._categoryOf?.Invoke(other.Values[row])))
            {
                return false;
            }
        }

        return true;
    }

    // A change of kind can invalidate a UTC coordinate. A change of offset changes the source table.
    private static bool SameValue(T left, T right) => left switch
    {
        DateTime time when right is DateTime other => time.Kind == other.Kind && time == other,
        DateTimeOffset instant when right is DateTimeOffset other => instant.EqualsExact(other),
        _ => EqualityComparer<T>.Default.Equals(left, right),
    };

    private static int ValueHash(T value) => value switch
    {
        DateTime time => HashCode.Combine(time.Ticks, time.Kind),
        DateTimeOffset instant => HashCode.Combine(instant.Ticks, instant.Offset),
        _ => EqualityComparer<T>.Default.GetHashCode(value),
    };

    // The interfaces with a type need an equatable T, so read the items without one.
    private static bool HasSameItems(object? first, object? second)
    {
        return first is null || second is null
            ? first == second
            : ((IEnumerable)first).Cast<object>().SequenceEqual(((IEnumerable)second).Cast<object>());
    }

    /// <summary>Says whether a value is missing in itself. An object can say so even if its declared type cannot.</summary>
    internal static bool IsMissing(T value)
    {
        return CategorySet.IsMissing(value)
            || (!typeof(T).IsValueType && (value is INaValue number ? number.IsNa : ClassifyNumber(value).IsNaN));
    }

    internal static bool IsInfinite(T value) => ClassifyNumber(value).IsInfinite;

    // Categories can contain numbers that have no reader for a continuous axis. An object column can also mix types.
    private static (bool IsNaN, bool IsInfinite) ClassifyNumber(T value)
    {
        return value switch
        {
            double number => Check(number),
            float number => Check(number),
            Half number => Check(number),
            BFloat16 number => Check(number),
            NFloat number => Check(number),
            Decimal32 number => Check(number),
            Decimal64 number => Check(number),
            Decimal128 number => Check(number),
            NaFloat<double> number => Check(number),
            NaFloat<float> number => Check(number),
            NaFloat<Half> number => Check(number),
            NaFloat<BFloat16> number => Check(number),
            NaFloat<NFloat> number => Check(number),
            NaFloat<Decimal32> number => Check(number),
            NaFloat<Decimal64> number => Check(number),
            NaFloat<Decimal128> number => Check(number),
            _ => default,
        };

        static (bool, bool) Check<TNumber>(TNumber number)
            where TNumber : INumberBase<TNumber> => (TNumber.IsNaN(number), TNumber.IsInfinity(number));
    }
}
