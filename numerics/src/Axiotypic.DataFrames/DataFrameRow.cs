// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.DataFrames;

/// <summary>
/// A view over a single row of a <see cref="DataFrame"/>, exposing each cell as
/// a type-erased <see cref="SeriesValue"/>. Constructed via
/// <see cref="DataFrame.Rows"/>; the row keeps a reference to the parent frame.
/// </summary>
/// <remarks>
/// The view shows later changes to the frame. Reading a cell throws <see cref="IndexOutOfRangeException"/> if
/// shorter columns have replaced the ones that held the row.
/// </remarks>
public readonly record struct DataFrameRow : IReadOnlyList<SeriesValue>
{
    private readonly DataFrame _df;
    private readonly int _rowIndex;

    internal DataFrameRow(DataFrame df, int rowIndex)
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
    /// and a <see cref="DateTimeOffset"/> keeps its offset. It reads the column that is at this position now,
    /// even if the frame has replaced the one that was there when the row was made. It checks only this column, so it does
    /// not matter whether another column still has this row.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The frame has no column at <paramref name="columnIndex"/>.</exception>
    /// <exception cref="ArgumentException">The column does not hold elements of type <typeparamref name="T"/>.</exception>
    /// <exception cref="ArgumentNullException">A caller that shares the frame's list of columns has set the column to
    /// <see langword="null"/>.</exception>
    /// <exception cref="IndexOutOfRangeException">The column has the right type but is now too short to hold this row.</exception>
    [return: MaybeNull]
    public T GetValue<T>(int columnIndex) where T : IEquatable<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegative(columnIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(columnIndex, Count);
        // A caller that shares the list of columns can put null in it without the frame's checks.
        var column = _df[columnIndex]
            ?? throw new ArgumentNullException(nameof(columnIndex), $"Column {columnIndex} is null.");
        return DataFrameExtensions.RequireColumn<T>(column, columnIndex, nameof(columnIndex))[_rowIndex];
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
        private readonly DataFrameRow _row;
        private int _index;

        internal Enumerator(DataFrameRow row)
        {
            _row = row;
            _index = -1;
        }

        /// <summary>
        /// Gets the cell at the enumerator's current position. Throws
        /// <see cref="InvalidOperationException"/> when accessed before
        /// the first <see cref="MoveNext"/> or after the enumerator has
        /// run past the end.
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

        /// <summary>Advances the enumerator to the next cell. Returns <see langword="false"/> at end-of-row.</summary>
        public bool MoveNext()
        {
            return RowEnumeration.MoveNext(ref _index, _row.Count);
        }

        void IEnumerator.Reset()
        {
            throw new NotSupportedException();
        }

        /// <summary>No-op. The struct enumerator owns no resources.</summary>
        public readonly void Dispose()
        {
        }
    }
}
