// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.DataFrames;

/// <summary>
/// A view over a single row of a <see cref="ReadOnlyDataFrame"/>. Each cell is
/// exposed as a type-erased <see cref="SeriesValue"/>. Constructed via
/// <see cref="ReadOnlyDataFrame.Rows"/>.
/// </summary>
public readonly record struct ReadOnlyDataFrameRow : IReadOnlyList<SeriesValue>
{
    private readonly ReadOnlyDataFrame _df;
    private readonly int _rowIndex;

    internal ReadOnlyDataFrameRow(ReadOnlyDataFrame df, int rowIndex)
    {
        _df = df;
        _rowIndex = rowIndex;
    }

    /// <summary>Gets the cell at the given column <paramref name="index"/>.</summary>
    /// <remarks>
    /// A <see cref="SeriesValue"/> does not keep everything about a timestamp. A <see cref="DateTime"/> keeps its ticks
    /// but becomes UTC, whatever its <see cref="DateTime.Kind"/>, so a local 09:00 becomes 09:00 UTC. A
    /// <see cref="DateTimeOffset"/> keeps its instant but its offset becomes zero, which can change the date. The same
    /// applies to <see cref="NaValue{T}"/> over either type. Use <see cref="GetValue{T}"/> to read the stored value.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The frame has no column at <paramref name="index"/>.</exception>
    public SeriesValue this[int index] => _df is null
        ? throw new ArgumentOutOfRangeException(nameof(index))
        : _df[index].GetValue(_rowIndex);

    /// <summary>Gets the value that the column at <paramref name="columnIndex"/> stores for this row, unchanged.</summary>
    /// <typeparam name="T">
    /// The element type of the column. It must match exactly, because nothing is converted. A column that allows NA needs
    /// its wrapper, such as <see cref="NaValue{T}"/> over <see cref="DateTime"/>.
    /// </typeparam>
    /// <param name="columnIndex">The zero-based position of the column.</param>
    /// <returns>The stored value. It is null if <typeparamref name="T"/> is <see cref="string"/> and no text was stored.</returns>
    /// <remarks>
    /// This returns the same value as the typed column, so a <see cref="DateTime"/> keeps its <see cref="DateTime.Kind"/>
    /// and a <see cref="DateTimeOffset"/> keeps its offset. A read-only frame keeps its columns, so the row
    /// stays valid. A later write to storage that a column shares still shows here.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The frame has no column at <paramref name="columnIndex"/>.</exception>
    /// <exception cref="ArgumentException">The column does not hold elements of type <typeparamref name="T"/>.</exception>
    [return: MaybeNull]
    public T GetValue<T>(int columnIndex) where T : IEquatable<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegative(columnIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(columnIndex, Count);
        return DataFrameExtensions.RequireColumn<T>(_df[columnIndex], columnIndex, nameof(columnIndex))[_rowIndex];
    }

    /// <summary>Gets the number of cells (columns) in the row.</summary>
    public int Count => _df?.Count ?? 0;

    /// <summary>
    /// Returns a struct enumerator over the cells of this row. A <c>foreach</c> loop on this type
    /// uses the struct directly, without allocating an enumerator object.
    /// </summary>
    public Enumerator GetEnumerator()
    {
        return new(this);
    }

    IEnumerator<SeriesValue> IEnumerable<SeriesValue>.GetEnumerator()
    {
        return GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>A struct enumerator over a row's cells.</summary>
    public struct Enumerator : IEnumerator<SeriesValue>
    {
        private readonly ReadOnlyDataFrameRow _row;
        private int _index;

        internal Enumerator(ReadOnlyDataFrameRow row)
        {
            _row = row;
            _index = -1;
        }

        /// <summary>
        /// Gets the cell at the enumerator's current position. Throws
        /// <see cref="InvalidOperationException"/> when accessed before
        /// the first <see cref="MoveNext"/> or after enumeration ends.
        /// </summary>
        public readonly SeriesValue Current
        {
            get
            {
                RowEnumeration.ThrowIfInvalid(_index, _row.Count);
                return _row[_index];
            }
        }

        readonly object? IEnumerator.Current => Current;

        /// <summary>Advances the enumerator to the next cell.</summary>
        public bool MoveNext()
        {
            return RowEnumeration.MoveNext(ref _index, _row.Count);
        }

        void IEnumerator.Reset()
        {
            throw new NotSupportedException();
        }

        /// <summary>No-op.</summary>
        public readonly void Dispose()
        {
        }
    }
}
