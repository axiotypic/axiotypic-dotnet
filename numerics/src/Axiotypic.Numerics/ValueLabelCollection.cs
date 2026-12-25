// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics;

/// <summary>
/// Type-erased base for <see cref="ValueLabelCollection{T}"/>. Most callers
/// should work with the generic form; the non-generic base exists primarily
/// for serialization.
/// </summary>
[JsonConverter(typeof(ValueLabelCollectionJsonConverter))]
public abstract class ValueLabelCollection : IReadOnlyValueLabelCollection
{
    /// <summary>Initializes the base class.</summary>
    protected internal ValueLabelCollection()
    {
    }

    // Virtual, not abstract, because a class outside this assembly can derive from this one.
    internal virtual ReadOnlyValueLabelCollection ToReadOnly()
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// A mutable collection of human-readable labels associated with values of type
/// <typeparamref name="T"/>, used by a <see cref="Series{T}"/> to map data values to
/// display labels.
/// </summary>
/// <remarks>
/// A series keeps a reference to the collection, so a later change shows in every series it is attached to. The label of
/// a value cannot be changed in place: remove the pair and add a new one. Pass <c>copy: true</c> to
/// <see cref="Series{T}.Slice(int, int, bool)"/> for an independent copy.
/// </remarks>
public sealed class ValueLabelCollection<T> : ValueLabelCollection, IValueLabelCollection<T>
    where T : IEquatable<T>
{
    // Neither index holds a position, because a removal changes the position of every later pair.
    private Dictionary<T, string>? _labels;
    private Dictionary<string, T>? _values;
    private readonly ListCollection<ValueLabel<T>> _valueLabels;

    /// <summary>Creates an empty collection.</summary>
    public ValueLabelCollection() : this(0)
    {
    }

    internal ValueLabelCollection(int capacity)
    {
        _valueLabels = new ListCollection<ValueLabel<T>>(capacity);
        if (capacity > 0)
        {
            _labels = new(capacity, SeededEqualityComparer<T>.Instance);
            _values = new(capacity, StringComparer.Ordinal);
        }
    }

    /// <summary>Creates a collection with a copy of the pairs in <paramref name="dataLabels"/>.</summary>
    /// <exception cref="ArgumentNullException">The collection, a value or a label is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value or a label occurs twice.</exception>
    public ValueLabelCollection(IEnumerable<ValueLabel<T>> dataLabels)
        : this(ToCollection(dataLabels), nameof(dataLabels))
    {
    }

    private static ListCollection<ValueLabel<T>> ToCollection(IEnumerable<ValueLabel<T>> dataLabels)
    {
        ArgumentNullException.ThrowIfNull(dataLabels);
        return [.. dataLabels];
    }

    private ValueLabelCollection(ListCollection<ValueLabel<T>> valueLabels, string parameterName)
    {
        if (valueLabels.Count > 0)
        {
            (_labels, _values) = BuildIndexes(valueLabels.AsSpan(), parameterName);
        }

        _valueLabels = valueLabels;
    }

    /// <summary>Indexes the labels by value, and the values by label.</summary>
    /// <param name="valueLabels">The pairs.</param>
    /// <param name="parameterName">The parameter through which the caller of the public member gave the pairs.</param>
    /// <exception cref="ArgumentNullException">A value or a label is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value or a label occurs twice.</exception>
    internal static (Dictionary<T, string> Labels, Dictionary<string, T> Values) BuildIndexes(
        ReadOnlySpan<ValueLabel<T>> valueLabels, string parameterName)
    {
        var labels = new Dictionary<T, string>(valueLabels.Length, SeededEqualityComparer<T>.Instance);
        var values = new Dictionary<string, T>(valueLabels.Length, StringComparer.Ordinal);

        foreach (var entry in valueLabels)
        {
            ThrowIfNull(entry, parameterName);

            if (!labels.TryAdd(entry.Value, entry.Label))
            {
                throw new ArgumentException(
                    $"Duplicate value '{MessageText.Describe(entry.Value)}' in value label collection.", parameterName);
            }

            if (!values.TryAdd(entry.Label, entry.Value))
            {
                throw new ArgumentException(
                    $"Duplicate label '{MessageText.Describe(entry.Label)}' in value label collection.", parameterName);
            }
        }

        return (labels, values);
    }

    /// <summary>
    /// Gets the label for <paramref name="data"/>, or adds one. Setting cannot replace a label. Call
    /// <see cref="Remove(ValueLabel{T})"/> first.
    /// </summary>
    /// <exception cref="KeyNotFoundException">No label is registered for <paramref name="data"/> on get.</exception>
    /// <exception cref="ArgumentNullException">The value or the label is <see langword="null"/> on set.</exception>
    /// <exception cref="ArgumentException">The value or the label is already registered on set.</exception>
    public string this[T data]
    {
        get => TryGetLabel(data, out var label)
            ? label
            : throw new KeyNotFoundException($"Data {MessageText.Describe(data)} not found.");
        set => Add(data, value, nameof(value));
    }

    /// <summary>Gets the number of value-label pairs in the collection.</summary>
    public int Count => _valueLabels.Count;

    bool ICollection<ValueLabel<T>>.IsReadOnly => false;

    /// <summary>Adds <paramref name="label"/> to the collection.</summary>
    /// <exception cref="ArgumentNullException">The value or label is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value or label is already registered.</exception>
    public void Add(ValueLabel<T> label)
    {
        if (!TryAdd(label))
        {
            throw AlreadyRegistered(nameof(label));
        }
    }

    internal bool TryAdd(ValueLabel<T> label)
    {
        ThrowIfNull(label, nameof(label));

        if (!LabelsByValue.TryAdd(label.Value, label.Label))
        {
            return false;
        }

        if (!ValuesByLabel.TryAdd(label.Label, label.Value))
        {
            _ = LabelsByValue.Remove(label.Value);
            return false;
        }

        _valueLabels.Add(label);
        return true;
    }

    // ArgumentNullException.ThrowIfNull would box the value.
    private static void ThrowIfNull(ValueLabel<T> label, string parameterName)
    {
        if (label.Value is null || label.Label is null)
        {
            throw new ArgumentNullException(parameterName);
        }
    }

    /// <summary>Adds <paramref name="data"/> with the given <paramref name="label"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="label"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> or <paramref name="label"/> is already registered.</exception>
    public void Add(T data, string label)
    {
        Add(data, label, nameof(label));
    }

    private void Add(T data, string label, string labelName)
    {
        if (data is null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        ArgumentNullException.ThrowIfNull(label, labelName);

        if (!TryAdd((data, label)))
        {
            throw AlreadyRegistered(labelName);
        }
    }

    private static ArgumentException AlreadyRegistered(string parameterName)
    {
        return new ArgumentException("The value or label is already registered.", parameterName);
    }

    /// <summary>Returns a read-only snapshot of this collection.</summary>
    public ReadOnlyValueLabelCollection<T> AsReadOnly()
    {
        return new ReadOnlyValueLabelCollection<T>(_valueLabels.AsReadOnly(), nameof(_valueLabels));
    }

    internal override ReadOnlyValueLabelCollection ToReadOnly()
    {
        return AsReadOnly();
    }

    /// <summary>Removes all value-label pairs.</summary>
    public void Clear()
    {
        _valueLabels.Clear();
        _labels?.Clear();
        _values?.Clear();
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="item"/> matches a registered value-label pair.</summary>
    public bool Contains(ValueLabel<T> item)
    {
        return TryGetLabel(item.Value, out var label) && label == item.Label;
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="label"/> is registered for any value.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    public bool ContainsLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return _values is not null && _values.ContainsKey(label);
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="value"/> has any registered label.</summary>
    public bool ContainsValue(T value)
    {
        return TryGetLabel(value, out _);
    }

    /// <summary>Returns an enumerator over the value-label pairs. It fails if the collection changes.</summary>
    public IEnumerator<ValueLabel<T>> GetEnumerator()
    {
        return _valueLabels.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    void ICollection<ValueLabel<T>>.CopyTo(ValueLabel<T>[] array, int arrayIndex)
    {
        ArgumentNullException.ThrowIfNull(array);
        ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);

        if (array.Length - arrayIndex < _valueLabels.Count)
        {
            throw new ArgumentException(
                "The destination array is not long enough to copy all the items in the collection.");
        }

        for (var i = 0; i < _valueLabels.Count; i++)
        {
            array[arrayIndex + i] = _valueLabels[i];
        }
    }

    /// <summary>Removes <paramref name="item"/>; returns <see langword="true"/> when it was found and removed.</summary>
    public bool Remove(ValueLabel<T> item)
    {
        if (!Contains(item))
        {
            return false;
        }

        _ = LabelsByValue.Remove(item.Value);
        _ = ValuesByLabel.Remove(item.Label);
        return _valueLabels.Remove(item);
    }

    /// <summary>
    /// Tries to find the label registered for <paramref name="value"/>. Returns
    /// <see langword="true"/> on hit (with <paramref name="label"/> set to the
    /// label) and <see langword="false"/> on miss (with <paramref name="label"/>
    /// set to <see cref="string.Empty"/>).
    /// </summary>
    public bool TryGetLabel(T value, out string label)
    {
        // A default pair has a null value when T is a reference type, and a dictionary rejects null keys.
        if (value is not null && _labels is not null && _labels.TryGetValue(value, out var found))
        {
            label = found;
            return true;
        }

        label = string.Empty;
        return false;
    }

    /// <summary>
    /// Tries to find the value registered with <paramref name="label"/>. Returns
    /// <see langword="true"/> on hit (with <paramref name="value"/> set to the
    /// value) and <see langword="false"/> on miss.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    public bool TryGetValue(string label, out T value)
    {
        ArgumentNullException.ThrowIfNull(label);

        value = default!;
        return _values is not null && _values.TryGetValue(label, out value!);
    }

    // Non-empty constructors build both indexes. Empty collections allocate on first insertion.
    private Dictionary<T, string> LabelsByValue => _labels ??= new(SeededEqualityComparer<T>.Instance);
    private Dictionary<string, T> ValuesByLabel => _values ??= new(StringComparer.Ordinal);
}
