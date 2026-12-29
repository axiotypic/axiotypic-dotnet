// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Content;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// A set of related data, organized as a collection of columns (<see cref="ReadOnlySeries"/>) of equal length.
/// </summary>
[JsonConverter(typeof(ReadOnlyDataFrameJsonConverter))]
[CollectionBuilder(typeof(ReadOnlyDataFrame), nameof(Create))]
public sealed class ReadOnlyDataFrame : IReadOnlyList<ReadOnlySeries>, IReadOnlyDataFrame, IContentSource
{
    /// <summary>The shared empty data frame.</summary>
    public static readonly ReadOnlyDataFrame Empty = new();

    private readonly ReadOnlyListCollection<ReadOnlySeries> _columns;

    // Column names are read-only, so the index is built once. Empty frames need no index. A frozen dictionary would
    // take several times as long to build, which many lookups would have to repay.
    private readonly Dictionary<string, int>? _nameIndex;

    private ReadOnlyDataFrame() : this([], null)
    {
    }

    /// <summary>Creates an unnamed read-only data frame from the supplied <paramref name="columns"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is <see langword="null"/> or contains <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The columns are not all of equal length.</exception>
    public ReadOnlyDataFrame(ReadOnlyListCollection<ReadOnlySeries> columns) : this(columns, null)
    {
    }

    /// <summary>Creates a read-only data frame from the supplied <paramref name="columns"/> with the given <paramref name="name"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is <see langword="null"/> or contains <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The columns are not all of equal length.</exception>
    public ReadOnlyDataFrame(ReadOnlyListCollection<ReadOnlySeries> columns, string? name)
    {
        ArgumentNullException.ThrowIfNull(columns);
        SeriesArgumentExtensions.ValidateColumns(columns.AsSpan(), nameof(columns));

        Name = name;

        _columns = columns;

        _nameIndex = BuildNameIndex(columns);
    }

    private static Dictionary<string, int>? BuildNameIndex(ReadOnlyListCollection<ReadOnlySeries> columns)
    {
        if (columns.Count == 0)
        {
            return null;
        }

        var index = new Dictionary<string, int>(columns.Count, StringComparer.Ordinal);

        for (var i = 0; i < columns.Count; i++)
        {
            var columnName = columns[i].Name;
            if (columnName is null)
            {
                continue;
            }

            // Keep the first column when names are duplicated.
            _ = index.TryAdd(columnName, i);
        }

        return index;
    }

    /// <summary>Gets the column at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside <c>[0, Count)</c>.</exception>
    public ReadOnlySeries this[int index] => _columns[index];

    /// <summary>
    /// Gets the column with the given <paramref name="name"/>, or
    /// <see langword="null"/> when no column has that name. The names are indexed when the frame is created,
    /// so a lookup is O(1).
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public ReadOnlySeries? this[string name]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);
            return _nameIndex is not null && _nameIndex.TryGetValue(name, out var index)
                ? _columns[index]
                : null;
        }
    }

    IReadOnlySeries? IReadOnlyDataFrame.this[string name] => this[name];

    IReadOnlySeries IReadOnlyDataFrame.this[int index] => this[index];

    /// <summary>
    /// A name for the data frame (optional).
    /// </summary>
    public string? Name { get; }

    /// <summary>Gets the number of columns.</summary>
    public int Count => _columns.Count;

    /// <summary>Gets the number of columns, the same as <see cref="Count"/>.</summary>
    public int ColumnCount => Count;

    /// <summary>Gets the number of rows, or zero if the frame has no columns.</summary>
    public int RowCount => Rows.Count;

    /// <summary>Gets the total number of cells in the frame (rows × columns).</summary>
    /// <exception cref="OverflowException">The cell count exceeds <see cref="int.MaxValue"/>.</exception>
    public int FlattenedLength => checked(ColumnCount * RowCount);

    /// <summary>Gets a row-wise view of the frame.</summary>
    public ReadOnlyDataFrameRowCollection Rows => new(this);

    /// <summary>Returns an enumerator over the columns.</summary>
    public IEnumerator<ReadOnlySeries> GetEnumerator()
    {
        return _columns.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable)_columns).GetEnumerator();
    }

    /// <summary>Collection-initializer-friendly factory; copies <paramref name="columns"/> into a fresh internal collection.</summary>
    public static ReadOnlyDataFrame Create(ReadOnlySpan<ReadOnlySeries> columns)
    {
        return new ReadOnlyDataFrame(ReadOnlyListCollection.Create(columns));
    }

    /// <summary>Creates an unnamed read-only data frame from the supplied <paramref name="columns"/>, in that order.</summary>
    /// <param name="columns">
    /// The columns. The frame copies the array, so a later change to the array does not change the frame, but it shares
    /// each series. If there are no columns or the array is <see langword="null"/>, the frame is empty.
    /// </param>
    /// <exception cref="ArgumentNullException">One of the <paramref name="columns"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">The columns are not all of equal length.</exception>
    public static ReadOnlyDataFrame Create(params ReadOnlySeries[]? columns)
    {
        return Create((ReadOnlySpan<ReadOnlySeries>)columns);
    }

    /// <summary>
    /// Describes the frame as a table of its first and last rows, with the number of rows and columns. It reads only the rows that it
    /// shows.
    /// </summary>
    /// <param name="options">The culture, the formatters, and the most rows and digits to show.</param>
    /// <returns>The table, or a sentence if the frame has no columns. A narrow terminal can leave out columns from the middle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public RichContent ToContent(ContentOptions options) => DataContent.Describe(this, RowCount, options);

    /// <summary>
    /// Returns the content of the frame as text, in the invariant culture. It shows at most 20 rows and
    /// rounds floating-point numbers to 6 significant digits. For other limits or another culture, use
    /// <see cref="TextContentWriter.Render"/>.
    /// </summary>
    public override string ToString() => TextContentWriter.Render(this);

    IEnumerable<IReadOnlySeries> IReadOnlyDataFrame.GetReadOnlySeriesEnumerable()
    {
        return this;
    }
}
