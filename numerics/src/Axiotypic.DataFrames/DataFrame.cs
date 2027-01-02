// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Content;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// A set of related data, organized as a collection of columns (<see cref="Series"/>) of equal length.
/// </summary>
[JsonConverter(typeof(DataFrameJsonConverter))]
[CollectionBuilder(typeof(DataFrame), nameof(Create))]
public sealed class DataFrame : IList<Series>, IReadOnlyDataFrame, IContentSource, IPreviewSource
{
    private readonly ListCollection<Series> _columns;

    /// <summary>Creates an empty, unnamed data frame.</summary>
    public DataFrame() : this(new OwnedColumns(0), null)
    {
    }

    /// <summary>Creates an empty data frame with the given <paramref name="name"/>.</summary>
    public DataFrame(string name) : this(new OwnedColumns(0), name)
    {
    }

    /// <summary>
    /// Creates an unnamed data frame from the supplied <paramref name="columns"/>. It keeps the
    /// collection and names each unnamed column, as
    /// <see cref="DataFrame(ListCollection{Series}, string?)"/> does.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is <see langword="null"/> or contains <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The columns are not all of equal length.</exception>
    public DataFrame(ListCollection<Series> columns) : this(columns, null)
    {
    }

    /// <summary>
    /// Creates a data frame from the supplied <paramref name="columns"/> with the given
    /// <paramref name="name"/>. Each unnamed column receives the first unused number at or above its
    /// zero-based position. This skips names on later columns too.
    /// </summary>
    /// <remarks>
    /// The frame keeps <paramref name="columns"/> itself, not a copy. A later change to that collection
    /// changes the frame without the length checks that the frame's own members make.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is <see langword="null"/> or contains <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The columns are not all of equal length.</exception>
    public DataFrame(ListCollection<Series> columns, string? name)
    {
        ArgumentNullException.ThrowIfNull(columns);
        SeriesArgumentExtensions.ValidateColumns(columns.AsSpan(), nameof(columns));

        Name = name;

        _columns = columns;

        HashSet<string>? names = null;
        var next = 0;
        for (var i = 0; i < _columns.Count; i++)
        {
            var column = _columns[i];
            if (column.Name is not null)
            {
                continue;
            }

            names ??= GetColumnNames();
            next = Math.Max(next, i);
            column.Name = NextFreeName(names, ref next);
        }
    }

    /// <summary>
    /// Gets or replaces the first column with the given <paramref name="name"/> in current
    /// column order. When no column matches, get returns <see langword="null"/> and set
    /// appends a new column.
    /// </summary>
    /// <remarks>
    /// Both search the columns in order, because a name can change outside the frame.
    /// Set keeps the assigned series itself and renames it to <paramref name="name"/>, wherever else it
    /// is used. To give the column an independent name, use <see cref="SetSharedColumn{T}"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or the assigned value is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">
    /// The assigned value's length does not match the frame's other columns, or the frame already holds
    /// that series under another name.
    /// </exception>
    [DisallowNull]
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

            if (value.Name != name)
            {
                foreach (var column in _columns.AsSpan())
                {
                    if (ReferenceEquals(column, value))
                    {
                        throw new NumericsArgumentException(
                            "The frame already holds this series under another name. Assign the result of WithName instead.",
                            nameof(value));
                    }
                }
            }

            var index = FindColumnIndex(name);
            if (index >= 0)
            {
                EnsureCompatibleColumnLength(value, replacingIndex: index);
                _columns[index] = value;
            }
            else
            {
                EnsureCompatibleColumnLength(value);
                _columns.Add(value);
            }

            value.Name = name;
        }
    }

    /// <summary>
    /// Gets or sets the column at <paramref name="index"/>. Setting requires the new
    /// column's length to match the frame's other columns, and gives an unnamed column a
    /// positional default name, as in <see cref="Add"/>.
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
            EnsureCompatibleColumnLength(value, replacingIndex: index);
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

    // Only a caller with the original list can bypass the frame's length checks.
    internal bool SharesColumnList => _columns is not OwnedColumns;

    /// <summary>Gets the number of columns, the same as <see cref="Count"/>.</summary>
    public int ColumnCount => Count;

    /// <summary>Gets the number of rows, or zero if the frame has no columns.</summary>
    public int RowCount => Rows.Count;

    /// <summary>
    /// Replaces the first column named <paramref name="name"/> or appends one if there is no match.
    /// The new column has its own name and shares the elements and existing metadata of <paramref name="column"/>
    /// as <see cref="Series{T}.WithName"/> does. The source keeps its name.
    /// </summary>
    /// <exception cref="ArgumentNullException">The name or column is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The length differs from the other columns, or a categorical
    /// column contains a value outside its categories.</exception>
    public void SetSharedColumn<T>(string name, Series<T> column) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(column);
        this[name] = column.WithName(name);
    }

    /// <summary>
    /// Returns a row-wise view of the frame. <c>frame.Rows[i]</c> exposes the
    /// <c>i</c>-th row across all columns. A <c>foreach</c> loop over them allocates nothing.
    /// </summary>
    public DataFrameRowCollection Rows => new(this);

    bool ICollection<Series>.IsReadOnly => _columns.IsReadOnly;

    /// <summary>
    /// Returns a read-only copy of the column collection. Each column is converted to a read-only
    /// view that shares its underlying data with the original column.
    /// </summary>
    /// <exception cref="NumericsArgumentException">A categorical column holds an element that is not in its category
    /// set.</exception>
    public ReadOnlyDataFrame AsReadOnly()
    {
        return new ReadOnlyDataFrame([.. _columns.Select(v => v.AsReadOnly())], Name);
    }

    /// <summary>
    /// Returns the index of the first column that equals <paramref name="item"/> in name and elements,
    /// or <c>-1</c> when there is none.
    /// </summary>
    public int IndexOf(Series item)
    {
        return _columns.IndexOf(item);
    }

    /// <summary>
    /// Inserts <paramref name="item"/> at the given <paramref name="index"/>. The
    /// new column's length must match the existing columns' length. An unnamed column
    /// receives a positional default name, as in <see cref="Add"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside <c>[0, Count]</c>.</exception>
    /// <exception cref="NumericsArgumentException"><paramref name="item"/>'s length does not match the frame.</exception>
    public void Insert(int index, Series item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _columns.Count);
        EnsureCompatibleColumnLength(item);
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
    /// Appends <paramref name="item"/> to the frame. Its length must match the existing columns.
    /// An unnamed column receives the first unused number at or above its zero-based position.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException"><paramref name="item"/>'s length does not match the frame.</exception>
    public void Add(Series item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureCompatibleColumnLength(item);
        _columns.Add(item);
        item.Name ??= GetUniqueAutoColumnName(_columns.Count - 1);
    }

    private string GetUniqueAutoColumnName(int preferredIndex)
    {
        var candidate = preferredIndex.ToString(CultureInfo.InvariantCulture);
        if (FindColumnIndex(candidate) < 0)
        {
            return candidate;
        }

        // Many of the next numbers can be names too, so collect the names once rather than search for each number.
        preferredIndex++;
        return NextFreeName(GetColumnNames(), ref preferredIndex);
    }

    private HashSet<string> GetColumnNames()
    {
        var names = new HashSet<string>(_columns.Count, StringComparer.Ordinal);
        foreach (var column in _columns.AsSpan())
        {
            if (column.Name is { } name)
            {
                _ = names.Add(name);
            }
        }

        return names;
    }

    // A batch assigns numbers in increasing order, so it never has to search past a number it assigned.
    private static string NextFreeName(HashSet<string> names, ref int next)
    {
        string candidate;
        do
        {
            candidate = next.ToString(CultureInfo.InvariantCulture);
            next++;
        }
        while (names.Contains(candidate));

        return candidate;
    }

    private void EnsureCompatibleColumnLength(Series candidate, int? replacingIndex = null)
    {
        // Replacing the only column may change the frame's row count.
        if (_columns.Count == 0 || (replacingIndex.HasValue && _columns.Count == 1))
        {
            return;
        }

        var expected = _columns[replacingIndex == 0 ? 1 : 0].Length;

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
    /// Removes the first column that equals <paramref name="item"/> in name and elements. Returns
    /// <see langword="true"/> when one was found and removed.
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

    /// <summary>
    /// Describes the frame as a table of its first and last rows, with the number of rows and columns. It reads only the rows that it
    /// shows.
    /// </summary>
    /// <param name="options">The culture, the formatters, and the most rows and digits to show.</param>
    /// <returns>The table, or a sentence if the frame has no columns. A narrow terminal can leave out columns from the middle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public RichContent ToContent(ContentOptions options) => DataContent.Describe(this, RowCount, options);

    RichContent IPreviewSource.ToPreview(ContentOptions options) => DataContent.Preview(this, RowCount, options);

    /// <summary>
    /// Returns the content of the frame as text, in the invariant culture. It shows at most 20 rows and
    /// rounds floating-point numbers to 6 significant digits. For other limits or another culture, use
    /// <see cref="TextContentWriter.Render"/>.
    /// </summary>
    public override string ToString() => TextContentWriter.Render(this);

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

    /// <summary>Creates an unnamed data frame that keeps <paramref name="columns"/>, not a copy.</summary>
    [OverloadResolutionPriority(1)]
    public static DataFrame Create(ListCollection<Series> columns)
    {
        return new DataFrame(columns);
    }

    /// <summary>Creates a data frame with the given <paramref name="name"/> that keeps <paramref name="columns"/>, not a copy.</summary>
    [OverloadResolutionPriority(1)]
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
        OwnedColumns copy = [with(columns.Length), .. columns];
        return new DataFrame(copy);
    }

    /// <summary>
    /// Creates an unnamed data frame from the supplied <paramref name="columns"/>, in that order. It names each unnamed
    /// column, as <see cref="DataFrame(ListCollection{Series}, string?)"/> does.
    /// </summary>
    /// <param name="columns">
    /// The columns. The frame copies the array, so a later change to the array does not change the frame, but it shares
    /// each series. If there are no columns or the array is <see langword="null"/>, the frame is empty.
    /// </param>
    /// <exception cref="ArgumentNullException">One of the <paramref name="columns"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The columns are not all of equal length.</exception>
    public static DataFrame Create(params Series[]? columns)
    {
        return Create((ReadOnlySpan<Series>)columns);
    }

    // Mark the lists that never leave the frame without adding a field to every frame.
    private sealed class OwnedColumns(int capacity) : ListCollection<Series>(capacity);
}
