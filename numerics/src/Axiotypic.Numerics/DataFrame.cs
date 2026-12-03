// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics;

/// <summary>
/// A set of related data, organised as a collection of columns (<see cref="Series"/>) of equal length,
/// optimised for serialization.
/// </summary>
[JsonConverter(typeof(DataFrameJsonConverter))]
[CollectionBuilder(typeof(DataFrame), nameof(Create))]
public sealed class DataFrame : IList<Series>, IReadOnlyDataFrame
{
    private readonly ListCollection<Series> _columns;

    /// <summary>Creates an empty, unnamed data frame.</summary>
    public DataFrame() : this([], null)
    {
    }

    /// <summary>Creates an empty data frame with the given <paramref name="name"/>.</summary>
    public DataFrame(string name) : this([], name)
    {
    }

    /// <summary>Creates an unnamed data frame from the supplied <paramref name="columns"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The columns are not all of equal length.</exception>
    public DataFrame(ListCollection<Series> columns) : this(columns, null)
    {
    }

    /// <summary>
    /// Creates a data frame from the supplied <paramref name="columns"/> with the given
    /// <paramref name="name"/>. Each column without a <see cref="Series.Name"/> receives
    /// a positional default ("0", "1", …).
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The columns are not all of equal length.</exception>
    public DataFrame(ListCollection<Series> columns, string? name)
    {
        ArgumentNullException.ThrowIfNull(columns);
        NumericsArgumentException.ThrowIfNotEqualLength(columns);

        Name = name;

        _columns = columns;

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in _columns)
        {
            ArgumentNullException.ThrowIfNull(column);
            if (column.Name is { } columnName)
            {
                _ = names.Add(columnName);
            }
        }

        var next = 0;
        for (var i = 0; i < _columns.Count; i++)
        {
            var column = _columns[i];
            if (column.Name is not null)
            {
                continue;
            }

            next = Math.Max(next, i);
            while (!names.Add(next.ToString(CultureInfo.InvariantCulture)))
            {
                next++;
            }
            column.Name = next.ToString(CultureInfo.InvariantCulture);
            next++;
        }
    }

    /// <summary>
    /// Gets or replaces the first column with the given <paramref name="name"/> in current
    /// column order. When no column matches, get returns <see langword="null"/> and set
    /// appends a new column.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or the assigned value is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The assigned value's length does not match the frame's other columns.</exception>
    public Series? this[string name]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);
            var index = FindColumnIndex(name);
            return index >= 0 ? _columns[index] : null;
        }
        set
        {
            ArgumentNullException.ThrowIfNull(name);
            ArgumentNullException.ThrowIfNull(value);

            var index = FindColumnIndex(name);
            if (index >= 0)
            {
                EnsureLengthMatchesOtherColumns(value, replacingIndex: index);
                _columns[index] = value;
            }
            else
            {
                EnsureCompatibleColumnLength(value, requireMatch: _columns.Count > 0);
                _columns.Add(value);
            }

            value.Name = name;
        }
    }

    /// <summary>
    /// Gets or sets the column at <paramref name="index"/>. Setting requires the new
    /// column's length to match the frame's other columns.
    /// </summary>
    /// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside <c>[0, Count)</c>.</exception>
    /// <exception cref="NumericsArgumentException">The assigned value's length does not match the frame's other columns.</exception>
    public Series this[int index]
    {
        get => _columns[index];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _columns.Count);
            EnsureLengthMatchesOtherColumns(value, replacingIndex: index);
            _columns[index] = value;
            value.Name ??= GetUniqueAutoColumnName(index);
        }
    }

    IReadOnlySeries? IReadOnlyDataFrame.this[string name] => this[name];

    IReadOnlySeries IReadOnlyDataFrame.this[int index] => this[index];

    /// <summary>
    /// A name for the data frame (optional).
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets the number of columns in the data frame.
    /// </summary>
    public int Count => _columns.Count;

    /// <summary>
    /// Returns a row-wise view of the frame. <c>frame.Rows[i]</c> exposes the
    /// <c>i</c>-th row across all columns; iteration uses zero-allocation struct
    /// enumerators.
    /// </summary>
    public DataFrameRowCollection Rows => new(this);

    bool ICollection<Series>.IsReadOnly => _columns.IsReadOnly;

    /// <summary>
    /// Returns a read-only copy of the column collection. Each column is converted to a read-only
    /// view that shares its underlying data with the original column.
    /// </summary>
    public ReadOnlyDataFrame AsReadOnly()
    {
        return new ReadOnlyDataFrame([.. _columns.Select(v => v.AsReadOnly())], Name);
    }

    /// <summary>Returns the index of <paramref name="item"/> within the column collection, or <c>-1</c> when not present.</summary>
    public int IndexOf(Series item)
    {
        return _columns.IndexOf(item);
    }

    /// <summary>
    /// Inserts <paramref name="item"/> at the given <paramref name="index"/>. The
    /// new column's length must match the existing columns' length.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException"><paramref name="item"/>'s length does not match the frame.</exception>
    public void Insert(int index, Series item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _columns.Count);
        EnsureCompatibleColumnLength(item, requireMatch: _columns.Count > 0);
        _columns.Insert(index, item);
        item.Name ??= GetUniqueAutoColumnName(index);
    }

    /// <summary>Removes the column at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside <c>[0, Count)</c>.</exception>
    public void RemoveAt(int index)
    {
        _columns.RemoveAt(index);
    }

    /// <summary>
    /// Appends <paramref name="item"/> to the frame. The new column's length must
    /// match the existing columns' length; if the column has no <see cref="Series.Name"/>,
    /// it receives a positional default ("0", "1", …).
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException"><paramref name="item"/>'s length does not match the frame.</exception>
    public void Add(Series item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureCompatibleColumnLength(item, requireMatch: _columns.Count > 0);
        _columns.Add(item);
        item.Name ??= GetUniqueAutoColumnName(_columns.Count - 1);
    }

    private string GetUniqueAutoColumnName(int preferredIndex)
    {
        var next = preferredIndex;
        while (true)
        {
            var candidate = next.ToString(CultureInfo.InvariantCulture);
            var exists = false;
            for (var i = 0; i < _columns.Count; i++)
            {
                if (_columns[i].Name == candidate)
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                return candidate;
            }

            next++;
        }
    }

    private void EnsureCompatibleColumnLength(Series candidate, bool requireMatch)
    {
        if (!requireMatch || _columns.Count == 0)
        {
            return;
        }

        var expected = _columns[0].Length;

        if (candidate.Length != expected)
        {
            NumericsArgumentException.Throw(
                $"Column length {candidate.Length} does not match the data frame's column length of {expected}.");
        }
    }

    // Replacing the only column may change the frame's row count.
    private void EnsureLengthMatchesOtherColumns(Series candidate, int replacingIndex)
    {
        if (_columns.Count <= 1)
        {
            return;
        }

        var referenceIndex = replacingIndex == 0 ? 1 : 0;
        var expected = _columns[referenceIndex].Length;

        if (candidate.Length != expected)
        {
            NumericsArgumentException.Throw(
                $"Column length {candidate.Length} does not match the data frame's column length of {expected}.");
        }
    }

    /// <summary>Removes all columns.</summary>
    public void Clear()
    {
        _columns.Clear();
    }

    /// <summary>Returns <see langword="true"/> if a column equals <paramref name="item"/> using the default equality comparer.</summary>
    public bool Contains(Series item)
    {
        return _columns.Contains(item);
    }

    /// <summary>Copies the frame's columns into <paramref name="array"/> starting at <paramref name="arrayIndex"/>.</summary>
    public void CopyTo(Series[] array, int arrayIndex)
    {
        _columns.CopyTo(array, arrayIndex);
    }

    /// <summary>
    /// Removes <paramref name="item"/> from the frame. Returns <see langword="true"/>
    /// when the column was found and removed.
    /// </summary>
    public bool Remove(Series item)
    {
        return _columns.Remove(item);
    }

    /// <summary>Returns an enumerator over the frame's columns.</summary>
    public IEnumerator<Series> GetEnumerator()
    {
        return _columns.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_columns).GetEnumerator();
    }

    IEnumerable<IReadOnlySeries> IReadOnlyDataFrame.GetReadOnlySeriesEnumerable()
    {
        return this;
    }

    private int FindColumnIndex(string name)
    {
        // Both the wrapped collection and the individual names can change outside this frame.
        var columns = _columns.AsSpan();
        for (var i = 0; i < columns.Length; i++)
        {
            if (columns[i].Name == name)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Creates an unnamed data frame wrapping <paramref name="columns"/>.</summary>
    [OverloadResolutionPriority(1)]
    public static DataFrame Create(ListCollection<Series> columns)
    {
        return new DataFrame(columns);
    }

    /// <summary>Creates a data frame wrapping <paramref name="columns"/> with the given <paramref name="name"/>.</summary>
    public static DataFrame Create(ListCollection<Series> columns, string? name)
    {
        return new DataFrame(columns, name);
    }

    /// <summary>
    /// Collection-initializer-friendly factory; copies <paramref name="columns"/>
    /// into a fresh internal collection.
    /// </summary>
    public static DataFrame Create(ReadOnlySpan<Series> columns)
    {
        return new DataFrame([with(columns.Length), .. columns]);
    }
}
