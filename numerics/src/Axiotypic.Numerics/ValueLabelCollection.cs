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
/// A <see cref="ValueLabelCollection{T}"/> is attached to a <see cref="Series{T}"/>
/// by reference; later mutation of the collection is visible to every series it was
/// attached to. The series does not subscribe to changes, so removing labels,
/// clearing the collection, or replacing a label via remove-and-add does not
/// invalidate any series that still references the collection. (The collection
/// does not support in-place relabeling of an existing value; setting the
/// indexer for a value that already has a label throws.) Pass <c>copy: true</c>
/// to <see cref="Series{T}.Slice(int, int, bool)"/> to take an isolated copy.
/// </remarks>
public sealed class ValueLabelCollection<T> : ValueLabelCollection, IValueLabelCollection<T>
    where T : IEquatable<T>
{
    private Dictionary<T, int>? _valueIndexLookup;
    private Dictionary<string, int>? _labelIndexLookup;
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
            _valueIndexLookup = new(capacity, SeededEqualityComparer<T>.Instance);
            _labelIndexLookup = new(capacity, StringComparer.Ordinal);
        }
    }

    /// <summary>Creates a collection seeded from <paramref name="dataLabels"/>.</summary>
    public ValueLabelCollection(IEnumerable<ValueLabel<T>> dataLabels)
        : this(ToCollection(dataLabels))
    {
    }

    private static ListCollection<ValueLabel<T>> ToCollection(IEnumerable<ValueLabel<T>> dataLabels)
    {
        ArgumentNullException.ThrowIfNull(dataLabels);
        return [.. dataLabels];
    }

    internal ValueLabelCollection(ListCollection<ValueLabel<T>> valueLabels)
    {
        ArgumentNullException.ThrowIfNull(valueLabels);

        if (valueLabels.Count > 0)
        {
            (_valueIndexLookup, _labelIndexLookup) = BuildIndexes(valueLabels.AsSpan());
        }

        _valueLabels = valueLabels;
    }

    internal static (Dictionary<T, int> Values, Dictionary<string, int> Labels) BuildIndexes(
        ReadOnlySpan<ValueLabel<T>> valueLabels)
    {
        var values = new Dictionary<T, int>(valueLabels.Length, SeededEqualityComparer<T>.Instance);
        var labels = new Dictionary<string, int>(valueLabels.Length, StringComparer.Ordinal);

        for (var i = 0; i < valueLabels.Length; i++)
        {
            var entry = valueLabels[i];
            ThrowIfNull(entry, nameof(valueLabels));

            if (!values.TryAdd(entry.Value, i))
            {
                throw new ArgumentException($"Duplicate value '{entry.Value}' in value label collection.", nameof(valueLabels));
            }

            if (!labels.TryAdd(entry.Label, i))
            {
                throw new ArgumentException($"Duplicate label '{entry.Label}' in value label collection.", nameof(valueLabels));
            }
        }

        return (values, labels);
    }

    /// <summary>
    /// Gets or sets the label for <paramref name="data"/>. Get throws when no label
    /// is registered for the value; set adds a new label (cannot rename an existing
    /// label — use <see cref="Remove(ValueLabel{T})"/> first to replace).
    /// </summary>
    /// <exception cref="KeyNotFoundException">No label is registered for <paramref name="data"/> on get.</exception>
    /// <exception cref="ArgumentException">A label is already registered for the value on set.</exception>
    public string this[T data]
    {
        get => TryGetLabel(data, out var label) ? label : throw new KeyNotFoundException($"Data {data} not found.");
        set => Add(data, value);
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
            throw new ArgumentException("The value or label is already registered.", nameof(label));
        }
    }

    internal bool TryAdd(ValueLabel<T> label)
    {
        ThrowIfNull(label, nameof(label));

        if (!ValueIndexLookup.TryAdd(label.Value, _valueLabels.Count))
        {
            return false;
        }

        if (!LabelIndexLookup.TryAdd(label.Label, _valueLabels.Count))
        {
            _ = ValueIndexLookup.Remove(label.Value);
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
        if (data is null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        ArgumentNullException.ThrowIfNull(label);
        Add((data, label));
    }

    /// <summary>Returns a read-only snapshot of this collection.</summary>
    public ReadOnlyValueLabelCollection<T> AsReadOnly()
    {
        return new ReadOnlyValueLabelCollection<T>(_valueLabels.AsReadOnly());
    }

    internal override ReadOnlyValueLabelCollection ToReadOnly()
    {
        return AsReadOnly();
    }

    /// <summary>Removes all value-label pairs.</summary>
    public void Clear()
    {
        _valueLabels.Clear();
        _valueIndexLookup?.Clear();
        _labelIndexLookup?.Clear();
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="item"/> matches a registered value-label pair.</summary>
    public bool Contains(ValueLabel<T> item)
    {
        return TryGetIndex(item.Value, out var index) && _valueLabels[index].Equals(item);
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="label"/> is registered for any value.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    public bool ContainsLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return _labelIndexLookup is not null && _labelIndexLookup.ContainsKey(label);
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="value"/> has any registered label.</summary>
    public bool ContainsValue(T value)
    {
        return TryGetIndex(value, out _);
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
        if (!TryGetIndex(item.Value, out var index) || !_valueLabels[index].Equals(item))
        {
            return false;
        }

        _ = ValueIndexLookup.Remove(item.Value);
        _ = LabelIndexLookup.Remove(_valueLabels[index].Label);

        _valueLabels.RemoveAt(index);

        for (var i = index; i < _valueLabels.Count; i++)
        {
            ValueIndexLookup[_valueLabels[i].Value] = i;
            LabelIndexLookup[_valueLabels[i].Label] = i;
        }

        return true;
    }

    /// <summary>
    /// Tries to find the label registered for <paramref name="value"/>. Returns
    /// <see langword="true"/> on hit (with <paramref name="label"/> set to the
    /// label) and <see langword="false"/> on miss (with <paramref name="label"/>
    /// set to <see cref="string.Empty"/>).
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
    /// <see langword="true"/> on hit (with <paramref name="value"/> set to the
    /// value) and <see langword="false"/> on miss.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    public bool TryGetValue(string label, out T value)
    {
        ArgumentNullException.ThrowIfNull(label);

        if (_labelIndexLookup is not null && _labelIndexLookup.TryGetValue(label, out var index))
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
        return value is not null && _valueIndexLookup is not null && _valueIndexLookup.TryGetValue(value, out index);
    }

    // Non-empty constructors build both indexes. Empty collections allocate on first insertion.
    private Dictionary<T, int> ValueIndexLookup => _valueIndexLookup ??= new(SeededEqualityComparer<T>.Instance);
    private Dictionary<string, int> LabelIndexLookup => _labelIndexLookup ??= new(StringComparer.Ordinal);
}
