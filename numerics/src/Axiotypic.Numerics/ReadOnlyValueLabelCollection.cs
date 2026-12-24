// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics;

/// <summary>
/// Type-erased base for <see cref="ReadOnlyValueLabelCollection{T}"/>. Most callers
/// should work with the generic form; the non-generic base exists primarily for
/// serialization and runtime polymorphism.
/// </summary>
[JsonConverter(typeof(ReadOnlyValueLabelCollectionJsonConverter))]
public abstract class ReadOnlyValueLabelCollection : IReadOnlyValueLabelCollection
{
    /// <summary>Initializes the base class.</summary>
    protected internal ReadOnlyValueLabelCollection()
    {
    }

    /// <summary>Creates a read-only collection with the pairs in <paramref name="valueLabels"/>.</summary>
    /// <exception cref="ArgumentNullException">The collection, a value or a label is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value or a label occurs twice.</exception>
    public static ReadOnlyValueLabelCollection<T> Create<T>(IEnumerable<ValueLabel<T>> valueLabels)
        where T : IEquatable<T>
    {
        if (valueLabels is ReadOnlyListCollection<ValueLabel<T>> readOnlyValueLabels)
        {
            return new ReadOnlyValueLabelCollection<T>(readOnlyValueLabels, nameof(valueLabels));
        }

        return new ReadOnlyValueLabelCollection<T>(valueLabels);
    }

    /// <summary>Copies the pairs in <paramref name="span"/>. Collection expressions call this method.</summary>
    /// <exception cref="ArgumentNullException">A value or a label is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value or a label occurs twice.</exception>
    public static ReadOnlyValueLabelCollection<T> Create<T>(ReadOnlySpan<ValueLabel<T>> span)
        where T : IEquatable<T>
    {
        if (span.Length == 0)
        {
            return ReadOnlyValueLabelCollection<T>.Empty;
        }

        return new ReadOnlyValueLabelCollection<T>(ReadOnlyListCollection.Create(span), nameof(span));
    }
}

/// <summary>
/// A read-only collection of <see cref="ValueLabel{T}"/> pairs mapping values of
/// type <typeparamref name="T"/> to display labels. Used by <see cref="ReadOnlySeries{T}"/>
/// to expose a stable view of the labels attached at construction time.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
[CollectionBuilder(typeof(ReadOnlyValueLabelCollection), nameof(Create))]
public sealed class ReadOnlyValueLabelCollection<T>
    : ReadOnlyValueLabelCollection,
      IReadOnlyValueLabelCollection<T>
    where T : IEquatable<T>
{
    /// <summary>The shared empty collection.</summary>
    public static readonly ReadOnlyValueLabelCollection<T> Empty = new([]);

    private readonly Dictionary<T, int> _valueIndexLookup;
    private readonly Dictionary<string, int> _labelIndexLookup;
    private readonly ReadOnlyListCollection<ValueLabel<T>> _valueLabels;

    /// <summary>Creates a read-only collection with a copy of the pairs in <paramref name="valueLabels"/>.</summary>
    /// <exception cref="ArgumentNullException">The collection, a value or a label is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value or a label occurs twice.</exception>
    public ReadOnlyValueLabelCollection(IEnumerable<ValueLabel<T>> valueLabels)
        : this(ToReadOnlyCollection(valueLabels), nameof(valueLabels))
    {
    }

    private static ReadOnlyListCollection<ValueLabel<T>> ToReadOnlyCollection(IEnumerable<ValueLabel<T>> valueLabels)
    {
        ArgumentNullException.ThrowIfNull(valueLabels);
        return [.. valueLabels];
    }

    internal ReadOnlyValueLabelCollection(ReadOnlyListCollection<ValueLabel<T>> valueLabels, string parameterName)
    {
        (_valueIndexLookup, _labelIndexLookup) = ValueLabelCollection<T>.BuildIndexes(valueLabels.AsSpan(), parameterName);

        _valueLabels = valueLabels;
    }

    /// <summary>Gets the label registered for <paramref name="value"/>.</summary>
    /// <exception cref="KeyNotFoundException">No label is registered for <paramref name="value"/>.</exception>
    public string this[T value] =>
        TryGetLabel(value, out var label)
            ? label
            : throw new KeyNotFoundException($"Value {MessageText.Describe(value)} not found.");

    /// <summary>Gets the number of value-label pairs.</summary>
    public int Count => _valueLabels.Count;

    /// <summary>Returns <see langword="true"/> when <paramref name="item"/> matches a registered pair.</summary>
    public bool Contains(ValueLabel<T> item)
    {
        return TryGetIndex(item.Value, out var index) && _valueLabels[index].Equals(item);
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="label"/> is registered for any value.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    public bool ContainsLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return _labelIndexLookup.ContainsKey(label);
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="value"/> has a registered label.</summary>
    public bool ContainsValue(T value)
    {
        return TryGetIndex(value, out _);
    }

    /// <summary>Returns an enumerator over the value-label pairs.</summary>
    public IEnumerator<ValueLabel<T>> GetEnumerator()
    {
        return _valueLabels.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>
    /// Tries to find the label registered for <paramref name="value"/>. Returns
    /// <see langword="true"/> on hit (with <paramref name="label"/> set) and
    /// <see langword="false"/> on miss (with <paramref name="label"/> set to
    /// <see cref="string.Empty"/>).
    /// </summary>
    public bool TryGetLabel(T value, out string label)
    {
        if (TryGetIndex(value, out var index))
        {
            label = _valueLabels[index].Label;
            return true;
        }

        label = string.Empty;
        return false;
    }

    /// <summary>
    /// Tries to find the value registered with <paramref name="label"/>. Returns
    /// <see langword="true"/> on hit (with <paramref name="value"/> set) and
    /// <see langword="false"/> on miss.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    public bool TryGetValue(string label, out T value)
    {
        ArgumentNullException.ThrowIfNull(label);

        if (_labelIndexLookup.TryGetValue(label, out var index))
        {
            value = _valueLabels[index].Value;
            return true;
        }

        value = default!;
        return false;
    }

    // A default pair has a null value when T is a reference type, and a dictionary rejects null keys.
    private bool TryGetIndex(T value, out int index)
    {
        index = -1;
        return value is not null && _valueIndexLookup.TryGetValue(value, out index);
    }

    /// <summary>
    /// Creates a mutable <see cref="ValueLabelCollection{T}"/> from this read-only collection.
    /// </summary>
    public ValueLabelCollection<T> ToValueLabelCollection()
    {
#pragma warning disable IDE0028 // Simplify collection initialization
#pragma warning disable IDE0306 // Simplify collection initialization
        return new(this);
#pragma warning restore IDE0306 // Simplify collection initialization
#pragma warning restore IDE0028 // Simplify collection initialization

    }
}
