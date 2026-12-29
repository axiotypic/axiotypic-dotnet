// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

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

    private readonly Dictionary<T, string> _labels;
    private readonly Dictionary<string, T> _values;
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
        (_labels, _values) = ValueLabelCollection<T>.BuildIndexes(valueLabels.AsSpan(), parameterName);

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
        return TryGetLabel(item.Value, out var label) && label == item.Label;
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="label"/> is registered for any value.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    public bool ContainsLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return _values.ContainsKey(label);
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="value"/> has a registered label.</summary>
    public bool ContainsValue(T value)
    {
        return TryGetLabel(value, out _);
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
        // A default pair has a null value when T is a reference type, and a dictionary rejects null keys.
        if (value is not null && _labels.TryGetValue(value, out var found))
        {
            label = found;
            return true;
        }

        label = string.Empty;
        return false;
    }

    /// <inheritdoc />
    public bool TryGetValue(string label, [MaybeNullWhen(false)] out T value)
    {
        ArgumentNullException.ThrowIfNull(label);
        return _values.TryGetValue(label, out value);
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
