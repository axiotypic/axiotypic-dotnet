// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the position of each element's category in the order, where 0 is the lowest category.
    /// </summary>
    /// <remarks>
    /// The positions are ranks. They say which of two values is the higher and not by how much, so
    /// they suit statistics that use ranks, such as Spearman's correlation, and not a mean. A missing
    /// element has no position, and its code is NA. The new series has the same name.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The series has no ordered categories, or an element
    /// is neither a category nor missing.</exception>
    public static Series<NaInt<int>> CategoryCodes<T>(this IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var categories = GetOrderedCategories(series);
        var values = series.AsReadOnlySpan();
        var codes = new NaInt<int>[values.Length];

        for (var i = 0; i < values.Length; i++)
        {
            var index = OrderedPosition(categories, values[i]);
            codes[i] = index < 0 ? NaInt<int>.Na : index;
        }

        return new Series<NaInt<int>>(codes, series.Name);
    }

    /// <summary>
    /// Counts the elements in each category, in a new array. The counts are in the order in which the
    /// category set lists its categories, and a category that no element has is counted as zero.
    /// </summary>
    /// <remarks>
    /// The categories need no order. A missing element is not counted, unless an unordered set lists
    /// the missing value as a category.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The series has no categories, or an element is
    /// neither a category nor missing.</exception>
    public static int[] CategoryCounts<T>(this IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var categories = GetCategories(series);
        var counts = new int[categories.Count];

        if (categories.IsOrdered)
        {
            _ = CountOrdered(series.AsReadOnlySpan(), categories, counts, out _);
        }
        else
        {
            CountUnordered(series.AsReadOnlySpan(), categories, counts);
        }

        return counts;
    }

    private static void CountUnordered<T>(
        ReadOnlySpan<T> values, IReadOnlyCategorySet<T> categories, Span<int> counts)
        where T : IEquatable<T>
    {
        var positions = new UnorderedPositions<T>(categories);

        foreach (var value in values)
        {
            var index = positions.Find(value);

            if (index >= 0)
            {
                counts[index]++;
            }
        }
    }

    /// <summary>
    /// Gets the position of each value's category by the rules of the set. Returns <see langword="false"/> if a value is
    /// missing, after it has checked them all.
    /// </summary>
    private static bool TryGetPositions<T>(
        ReadOnlySpan<T> values, IReadOnlyCategorySet<T> categories, Span<int> positions)
        where T : IEquatable<T>
    {
        var unordered = categories.IsOrdered ? null : new UnorderedPositions<T>(categories);
        var isComplete = true;

        for (var i = 0; i < values.Length; i++)
        {
            var value = values[i];

            if (CategorySet.IsMissing(value))
            {
                // A later value can still be one that the set does not hold.
                isComplete = false;
                continue;
            }

            positions[i] = unordered is null ? OrderedPosition(categories, value) : unordered.Find(value);
        }

        return isComplete;
    }

    private static IDictionary<CategoryKey<T>, int> IndexCategories<T>(
        IReadOnlyCategorySet<T> categories, out bool hiddenComparer, out bool[]? missingCategories)
        where T : IEquatable<T>
    {
        // An unordered set gives no positions, so they are taken from the order in which it lists
        // its categories. The key is a struct so that an unordered set can list null.
        var comparers = CategorySet.GetComparers(categories);
        var sort = comparers.Sort;
        hiddenComparer = comparers.Equality is null && sort is null;
        var equality = comparers.GetTableEquality(categories.Count);
        IDictionary<CategoryKey<T>, int> positions = sort is null
            ? new Dictionary<CategoryKey<T>, int>(categories.Count,
                hiddenComparer ? new ExactKeyComparer<T>()
                : equality is null || equality == EqualityComparer<T>.Default ? null
                : new CategoryKeyComparer<T>(equality))
            : new SortedDictionary<CategoryKey<T>, int>(new CategoryKeyOrder<T>(sort));

        // An equality comparer may group a missing value with a real observation.
        // Only an explicitly listed missing category can receive a missing observation.
        missingCategories = null;
        var position = 0;
        foreach (var category in categories)
        {
            if (MissingValue<T>.Is(category))
            {
                (missingCategories ??= new bool[categories.Count])[position] = true;
            }

            var key = new CategoryKey<T>(category);
            if (hiddenComparer && positions is Dictionary<CategoryKey<T>, int> dictionary)
            {
                // The set may distinguish values that even this comparer merges, such as two copies of
                // one text. No single position can be cached for such a key.
                if (!dictionary.TryAdd(key, position))
                {
                    dictionary[key] = -1;
                }
            }
            else
            {
                positions.Add(key, position);
            }

            position++;
        }

        return positions;
    }

    /// <summary>Gets the lowest category that an element of a non-empty series has.</summary>
    /// <inheritdoc cref="CategoryQuantile{T}(IReadOnlySeries{T}, double)" path="/remarks"/>
    /// <inheritdoc cref="CategoryQuantile{T}(IReadOnlySeries{T}, double)" path="/exception"/>
    public static T CategoryMin<T>(this IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        return CategoryQuantile(series, 0.0);
    }

    /// <summary>Gets the highest category that an element of a non-empty series has.</summary>
    /// <inheritdoc cref="CategoryQuantile{T}(IReadOnlySeries{T}, double)" path="/remarks"/>
    /// <inheritdoc cref="CategoryQuantile{T}(IReadOnlySeries{T}, double)" path="/exception"/>
    public static T CategoryMax<T>(this IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        return CategoryQuantile(series, 1.0);
    }

    /// <summary>
    /// Gets the median category of a non-empty series: the lowest category that at least half of the
    /// elements are in or below. For an even number of elements, it is the lower of the two middle
    /// categories.
    /// </summary>
    /// <inheritdoc cref="CategoryQuantile{T}(IReadOnlySeries{T}, double)" path="/remarks"/>
    /// <inheritdoc cref="CategoryQuantile{T}(IReadOnlySeries{T}, double)" path="/exception"/>
    public static T CategoryMedian<T>(this IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        return CategoryQuantile(series, 0.5);
    }

    /// <summary>
    /// Gets the quantile category of a non-empty series at <paramref name="probability"/>: the lowest
    /// category for which the share of elements in it or below it reaches the probability.
    /// </summary>
    /// <remarks>
    /// The result is always one of the categories. It depends only on their order, so it is the same
    /// whatever values stand for them. It is the category whose position
    /// <see cref="QuantileMethod.InvertedCdf"/> gives for the positions of the elements. If any element
    /// is missing, the result is that missing value.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="probability"/> is not from 0 to 1.</exception>
    /// <exception cref="EmptySequenceException">The series is empty.</exception>
    /// <exception cref="NumericsArgumentException">The series has no ordered categories, or an element
    /// is neither a category nor missing.</exception>
    public static T CategoryQuantile<T>(this IReadOnlySeries<T> series, double probability)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        var categories = GetOrderedCategories(series);

        // The pattern also refuses NaN.
        if (probability is not (>= 0.0 and <= 1.0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(probability), probability, "A probability must be from 0 to 1.");
        }

        var values = series.AsReadOnlySpan();
        EmptySequenceException.ThrowIfEmpty(values);

        var counts = new int[categories.Count];

        if (CountOrdered(values, categories, counts, out var missing))
        {
            return missing!;
        }

        // The number of elements that must be in the category or below it. At least one, so that a
        // probability of zero gives the lowest category that occurs.
        var needed = Math.Max(Math.Ceiling(probability * values.Length), 1.0);
        var cumulative = 0L;

        for (var i = 0; i < counts.Length; i++)
        {
            cumulative += counts[i];

            if (cumulative >= needed)
            {
                return categories[i];
            }
        }

        // The counts add up to the number of elements, which is the most that can be needed.
        throw new InvalidOperationException("The category counts do not add up to the number of elements.");
    }

    /// <summary>
    /// Counts the elements in each ordered category. Returns <see langword="true"/> if an element is
    /// missing, with the first such element.
    /// </summary>
    private static bool CountOrdered<T>(
        ReadOnlySpan<T> values,
        IReadOnlyCategorySet<T> categories,
        Span<int> counts,
        out T? missing)
        where T : IEquatable<T>
    {
        var found = false;
        missing = default;

        foreach (var value in values)
        {
            var index = OrderedPosition(categories, value);

            if (index >= 0)
            {
                counts[index]++;
            }
            else if (!found)
            {
                found = true;
                missing = value;
            }
        }

        return found;
    }

    private static int OrderedPosition<T>(IReadOnlyCategorySet<T> categories, T value)
        where T : IEquatable<T>
    {
        if (MissingValue<T>.Is(value))
        {
            return -1;
        }

        var index = categories.IndexOf(value);
        if (index < 0)
        {
            // A series checks its elements, but its storage and its category set can both be changed
            // from outside it.
            CategoryValidation.ThrowNotCategory(value);
        }

        return index;
    }

    // The set does not say how it compares values, so it is asked. Putting the value in place of one
    // category leaves the same set only if the value is that category.
    private static int FindPosition<T>(IReadOnlyCategorySet<T> categories, T[] listed, T value)
        where T : IEquatable<T>
    {
        // Each check reads the whole set, so the categories that default equality matches are checked first.
        foreach (var isEqual in (ReadOnlySpan<bool>)[true, false])
        {
            for (var i = 0; i < listed.Length; i++)
            {
                var original = listed[i];
                if (EqualityComparer<T>.Default.Equals(original, value) != isEqual)
                {
                    continue;
                }

                listed[i] = value;
                var matches = categories.SetEquals(listed);
                listed[i] = original;

                if (matches)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static IReadOnlyCategorySet<T> GetCategories<T>(
        IReadOnlySeries<T> series, [CallerArgumentExpression(nameof(series))] string? name = null)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(series);

        if (!series.IsCategorical || series.Categories is not IReadOnlyCategorySet<T> categories)
        {
            throw new NumericsArgumentException("The series has no categories.", name);
        }

        return categories;
    }

    private static IReadOnlyCategorySet<T> GetOrderedCategories<T>(IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        var categories = GetCategories(series);

        if (!categories.IsOrdered)
        {
            throw new NumericsArgumentException(
                "The categories of the series have no order. Give it an ordered category set.", nameof(series));
        }

        return categories;
    }

    /// <summary>Finds the positions of values in the order in which an unordered set lists its categories.</summary>
    private sealed class UnorderedPositions<T>
        where T : IEquatable<T>
    {
        private readonly IReadOnlyCategorySet<T> _categories;
        private readonly IDictionary<CategoryKey<T>, int> _positions;
        private readonly bool _hiddenComparer;
        private readonly bool[]? _missingCategories;
        private T[]? _listed;

        public UnorderedPositions(IReadOnlyCategorySet<T> categories)
        {
            _categories = categories;
            _positions = IndexCategories(categories, out _hiddenComparer, out _missingCategories);
        }

        /// <summary>Gets the position of a value, or -1 if it is missing and the set does not list it.</summary>
        /// <exception cref="NumericsArgumentException">The value is neither a category nor missing.</exception>
        public int Find(T value)
        {
            var missing = MissingValue<T>.Is(value);
            if (missing && _missingCategories is null)
            {
                return -1;
            }

            var key = new CategoryKey<T>(value);

            var found = _positions.TryGetValue(key, out var index);
            if (!found || index < 0)
            {
                // Ask the set about unfamiliar or ambiguous values.
                index = _hiddenComparer && _categories.Contains(value)
                    ? FindPosition(_categories, _listed ??= [.. _categories], value)
                    : -1;

                if (index < 0)
                {
                    if (!missing)
                    {
                        CategoryValidation.ThrowNotCategory(value);
                    }

                    return -1;
                }

                if (!found)
                {
                    _positions.Add(key, index);
                }
            }

            return !missing || _missingCategories?[index] == true ? index : -1;
        }
    }

    private readonly record struct CategoryKey<T>(T Value);

    private sealed class CategoryKeyOrder<T>(IComparer<T> comparer) : IComparer<CategoryKey<T>>
    {
        public int Compare(CategoryKey<T> x, CategoryKey<T> y) => comparer.Compare(x.Value, y.Value);
    }

    private sealed class CategoryKeyComparer<T>(IEqualityComparer<T> comparer) : IEqualityComparer<CategoryKey<T>>
    {
        public bool Equals(CategoryKey<T> x, CategoryKey<T> y) => comparer.Equals(x.Value, y.Value);

        public int GetHashCode(CategoryKey<T> key) => key.Value is null ? 0 : comparer.GetHashCode(key.Value);
    }

    /// <summary>
    /// Tells apart the values that default equality merges, so that a set that hides its comparer is asked about each.
    /// </summary>
    private sealed class ExactKeyComparer<T> : IEqualityComparer<CategoryKey<T>>
    {
        public bool Equals(CategoryKey<T> x, CategoryKey<T> y) =>
            EqualityComparer<T>.Default.Equals(x.Value, y.Value) && GetDetail(x.Value) == GetDetail(y.Value);

        public int GetHashCode(CategoryKey<T> key) => HashCode.Combine(key.Value, GetDetail(key.Value));

        // What default equality ignores in the types that a series can hold: the sign of zero, the bits of a NaN, the
        // trailing zeros of a decimal, the kind of a DateTime and the offset of a DateTimeOffset.
        private static long GetDetail(T value)
        {
            return value switch
            {
                double number => BitConverter.DoubleToInt64Bits(number),
                float number => BitConverter.SingleToInt32Bits(number),
                Half number => BitConverter.HalfToInt16Bits(number),
                decimal number => GetDetail(number),
                DateTime time => (long)time.Kind,
                DateTimeOffset time => time.Offset.Ticks,
                NaFloat<double> number => BitConverter.DoubleToInt64Bits((double)number),
                NaFloat<float> number => BitConverter.SingleToInt32Bits((float)number),
                NaFloat<Half> number => BitConverter.HalfToInt16Bits((Half)number),
                NaValue<DateTime> { IsNa: false } time => (long)time.Value.Kind,
                NaValue<DateTimeOffset> { IsNa: false } time => time.Value.Offset.Ticks,
                _ => 0,
            };
        }

        private static long GetDetail(decimal number)
        {
            return decimal.IsNegative(number) ? ~(long)number.Scale : number.Scale;
        }
    }
}
