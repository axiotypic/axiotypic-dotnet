// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Compares dictionaries for structural equality using default key equality and <see cref="ValueComparer"/>.
/// </summary>
/// <remarks>
/// Equality and hashing depend on the stored entries, independently of each dictionary's lookup or sort comparer.
/// Iteration order is ignored, but the number of occurrences of each equal key/value pair matters.
/// For example, string keys "a" and "A" are distinct even in case-insensitive dictionaries.
/// Comparisons take expected linear time, but the time grows with the square of the count if most keys share a hash
/// code. Dictionaries that are sorted, have custom comparers or are of an unknown type can also need temporary storage
/// for the entries that follow the first difference in their order.
/// Two sorted dictionaries do not need that storage if each is a <see cref="SortedDictionary{TKey, TValue}"/>, a
/// <see cref="SortedList{TKey, TValue}"/> or a <see cref="ReadOnlySortedValueDictionary{TKey, TValue}"/>, but not a type
/// derived from one, and both use the same one of these orders: the default order of a primitive type, an enum,
/// <see cref="decimal"/>, <see cref="Int128"/>, <see cref="UInt128"/>, <see cref="Guid"/> or a date or time type,
/// <see cref="StringComparer.Ordinal"/>, or <see cref="StringComparer.OrdinalIgnoreCase"/>.
/// Comparing or hashing dictionaries that are nested too deeply for the stack throws
/// <see cref="InsufficientExecutionStackException"/>.
/// </remarks>
/// <typeparam name="TKey">The dictionary key type.</typeparam>
/// <typeparam name="TValue">The dictionary value type.</typeparam>
public sealed class DictionaryEqualityComparer<TKey, TValue>
    : IEqualityComparer<IReadOnlyDictionary<TKey, TValue>>,
      IEqualityComparer<IDictionary<TKey, TValue>>
    where TKey : notnull
{
    /// <summary>
    /// The singleton instance that uses <see cref="EqualityComparer{T}.Default"/> for values.
    /// </summary>
    public static readonly DictionaryEqualityComparer<TKey, TValue> Default = new();

    private readonly EntryEqualityComparer _entryComparer;

    private DictionaryEqualityComparer()
    {
        ValueComparer = EqualityComparer<TValue>.Default;
        _entryComparer = new(ValueComparer);
    }

    /// <summary>
    /// The value equality comparer used when comparing entries under the same key.
    /// </summary>
    public IEqualityComparer<TValue> ValueComparer { get; }

    /// <summary>
    /// Determines whether two <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> instances contain the same key/value entries.
    /// </summary>
    public bool Equals(ReadOnlyValueDictionary<TKey, TValue>? x, ReadOnlyValueDictionary<TKey, TValue>? y)
    {
        return Equals((IReadOnlyDictionary<TKey, TValue>?)x, y);
    }

    /// <summary>
    /// Determines whether two <see cref="ReadOnlySortedValueDictionary{TKey, TValue}"/> instances contain the same key/value entries.
    /// </summary>
    public bool Equals(ReadOnlySortedValueDictionary<TKey, TValue>? x, ReadOnlySortedValueDictionary<TKey, TValue>? y)
    {
        return Equals((IReadOnlyDictionary<TKey, TValue>?)x, y);
    }

    /// <inheritdoc/>
    public bool Equals(IReadOnlyDictionary<TKey, TValue>? x, IReadOnlyDictionary<TKey, TValue>? y)
    {
        return ReferenceEquals(x, y)
            || (x is not null && y is not null && x.Count == y.Count && EqualsCore(x, y, x.Count));
    }

    /// <inheritdoc/>
    [OverloadResolutionPriority(-1)] // Most dictionaries implement both interfaces, and a call has to choose one.
    public bool Equals(IDictionary<TKey, TValue>? x, IDictionary<TKey, TValue>? y)
    {
        return ReferenceEquals(x, y)
            || (x is not null && y is not null && x.Count == y.Count && EqualsCore(x, y, x.Count));
    }

    private bool EqualsCore(IEnumerable<KeyValuePair<TKey, TValue>> x, IEnumerable<KeyValuePair<TKey, TValue>> y, int count)
    {
        if (count == 0)
        {
            return true;
        }

        NestingGuard.EnsureStack<KeyValuePair<TKey, TValue>>(count);

        // Both sources must have unique keys under default equality before lookup can match their entries.
        var dictionaryX = BackingDictionary.Find(x);
        var dictionaryY = BackingDictionary.Find(y);
        if (dictionaryX is not null && dictionaryY is not null)
        {
            if (UsesDefaultKeyEquality(dictionaryX.Comparer) && UsesDefaultKeyEquality(dictionaryY.Comparer))
            {
                foreach (var entry in dictionaryX)
                {
                    if (!dictionaryY.TryGetValue(entry.Key, out var value) || !ValueComparer.Equals(entry.Value, value))
                    {
                        return false;
                    }
                }

                return true;
            }

            if (typeof(TKey) == typeof(string)
                && UsesOrdinalStringEquality(dictionaryX.Comparer) && UsesOrdinalStringEquality(dictionaryY.Comparer))
            {
                return EqualsOrdinalStringDictionaries((Dictionary<string, TValue>)(object)dictionaryX,
                    (Dictionary<string, TValue>)(object)dictionaryY);
            }
        }

        return EqualsInAnyOrder(x, y, count);
    }

    private bool EqualsInAnyOrder(IEnumerable<KeyValuePair<TKey, TValue>> x, IEnumerable<KeyValuePair<TKey, TValue>> y, int count)
    {
        using var left = x.GetEnumerator();
        using var right = y.GetEnumerator();

        // Skip the entries that match in order. Sorted dictionaries that are equal usually match throughout,
        // and then need no storage. The & makes both sides advance, even when the left one has ended.
        bool hasLeft, hasRight;
        while ((hasLeft = left.MoveNext()) & (hasRight = right.MoveNext()) && _entryComparer.Equals(left.Current, right.Current))
        {
            count--;
        }

        if (!hasLeft || !hasRight)
        {
            return hasLeft == hasRight;
        }

        if (HaveSameFixedOrder(x, y))
        {
            // Equal entries would have matched throughout, so there is no need to look at the rest.
            return false;
        }

        // A source comparer may distinguish keys that default equality considers equal. Count whole entries
        // so neither repeated keys nor repeated key/value pairs can match the same occurrence twice.
        // Update each count by reference before the next insertion; keep zero counts to avoid removal lookups.
        var entries = new Dictionary<KeyValuePair<TKey, TValue>, int>(Math.Max(count, 0), _entryComparer);
        var remaining = 0;
        do
        {
            ref var occurrences = ref CollectionsMarshal.GetValueRefOrAddDefault(entries, left.Current, out _);
            occurrences++;
            remaining++;
        }
        while (left.MoveNext());

        do
        {
            ref var occurrences = ref CollectionsMarshal.GetValueRefOrNullRef(entries, right.Current);
            if (Unsafe.IsNullRef(ref occurrences) || occurrences == 0)
            {
                return false;
            }

            occurrences--;
            remaining--;
        }
        while (right.MoveNext());

        return remaining == 0;
    }

    /// <summary>
    /// Determines whether two dictionaries must list equal entries in the same order.
    /// </summary>
    private static bool HaveSameFixedOrder(IEnumerable<KeyValuePair<TKey, TValue>> x, IEnumerable<KeyValuePair<TKey, TValue>> y)
    {
        if (FindSortComparer(x) is not { } comparer || !ReferenceEquals(comparer, FindSortComparer(y)))
        {
            return false;
        }

        // Without a comparer, strings sort by the culture that was current when each entry was added. The order of
        // another type can disagree with its equality, and so can any other comparer.
        return typeof(TKey) == typeof(string)
            ? ReferenceEquals(comparer, StringComparer.Ordinal) || ReferenceEquals(comparer, StringComparer.OrdinalIgnoreCase)
            : ReferenceEquals(comparer, Comparer<TKey>.Default) && DefaultOrderAgreesWithEquality;
    }

    private static IComparer<TKey>? FindSortComparer(IEnumerable<KeyValuePair<TKey, TValue>> source)
    {
        return source is SortedList<TKey, TValue> list && list.GetType() == typeof(SortedList<TKey, TValue>)
            ? list.Comparer
            : BackingDictionary.FindSorted(source)?.Comparer;
    }

    private static bool DefaultOrderAgreesWithEquality => typeof(TKey).IsPrimitive || typeof(TKey).IsEnum
        || typeof(TKey) == typeof(decimal) || typeof(TKey) == typeof(Int128) || typeof(TKey) == typeof(UInt128)
        || typeof(TKey) == typeof(Guid) || typeof(TKey) == typeof(DateTime) || typeof(TKey) == typeof(DateTimeOffset)
        || typeof(TKey) == typeof(DateOnly) || typeof(TKey) == typeof(TimeOnly) || typeof(TKey) == typeof(TimeSpan);

    private bool EqualsOrdinalStringDictionaries(Dictionary<string, TValue> x, Dictionary<string, TValue> y)
    {
        // Known ordinal comparers guarantee default-key uniqueness. Check the stored key as well as the value
        // so a case-insensitive lookup cannot make differently spelled entries structurally equal.
        var lookup = y.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (var entry in x)
        {
            if (!lookup.TryGetValue(entry.Key.AsSpan(), out var actualKey, out var value)
                || !string.Equals(entry.Key, actualKey, StringComparison.Ordinal)
                || !ValueComparer.Equals(entry.Value, value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool UsesDefaultKeyEquality(IEqualityComparer<TKey> comparer)
    {
        return ReferenceEquals(comparer, EqualityComparer<TKey>.Default)
            || (typeof(TKey) == typeof(string) && ReferenceEquals(comparer, StringComparer.Ordinal));
    }

    private static bool UsesOrdinalStringEquality(IEqualityComparer<TKey> comparer)
    {
        return UsesDefaultKeyEquality(comparer) || ReferenceEquals(comparer, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns a hash code for the specified <see cref="ReadOnlyValueDictionary{TKey, TValue}"/> based on its entries.
    /// </summary>
    public int GetHashCode(ReadOnlyValueDictionary<TKey, TValue> obj)
    {
        return GetHashCode((IReadOnlyDictionary<TKey, TValue>)obj);
    }

    /// <summary>
    /// Returns a hash code for the specified <see cref="ReadOnlySortedValueDictionary{TKey, TValue}"/> based on its entries.
    /// </summary>
    public int GetHashCode(ReadOnlySortedValueDictionary<TKey, TValue> obj)
    {
        return GetHashCode((IReadOnlyDictionary<TKey, TValue>)obj);
    }

    /// <inheritdoc/>
    public int GetHashCode(IReadOnlyDictionary<TKey, TValue> obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return GetHashCodeCore(obj, obj.Count);
    }

    /// <inheritdoc/>
    [OverloadResolutionPriority(-1)] // Most dictionaries implement both interfaces, and a call has to choose one.
    public int GetHashCode(IDictionary<TKey, TValue> obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return GetHashCodeCore(obj, obj.Count);
    }

    private int GetHashCodeCore(IEnumerable<KeyValuePair<TKey, TValue>> dictionary, int count)
    {
        NestingGuard.EnsureStack<KeyValuePair<TKey, TValue>>(count);

        // Keep the dictionary's struct enumerator unboxed. Derived types can expose different entries.
        return BackingDictionary.Find(dictionary) is { } source
            ? HashEntries(source.GetEnumerator(), count)
            : HashEntries(dictionary.GetEnumerator(), count);
    }

    private int HashEntries<TEnumerator>(TEnumerator entries, int count) where TEnumerator : IEnumerator<KeyValuePair<TKey, TValue>>
    {
        var hashCode = 0;
        using (entries)
        {
            while (entries.MoveNext())
            {
                // Addition is order-independent and preserves repeated entries that XOR would cancel.
                hashCode = unchecked(hashCode + _entryComparer.GetHashCode(entries.Current));
            }
        }

        return HashCode.Combine(count, hashCode);
    }

    private sealed class EntryEqualityComparer(IEqualityComparer<TValue> valueComparer) : IEqualityComparer<KeyValuePair<TKey, TValue>>
    {
        public bool Equals(KeyValuePair<TKey, TValue> x, KeyValuePair<TKey, TValue> y)
        {
            return EqualityComparer<TKey>.Default.Equals(x.Key, y.Key) && valueComparer.Equals(x.Value, y.Value);
        }

        public int GetHashCode(KeyValuePair<TKey, TValue> obj)
        {
            return HashCode.Combine(obj.Key, obj.Value is null ? 0 : valueComparer.GetHashCode(obj.Value));
        }
    }
}
