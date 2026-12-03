// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Numerics;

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
    public SeriesValue this[int index] => _df is null
        ? throw new ArgumentOutOfRangeException(nameof(index))
        : _df[index].GetValue(_rowIndex);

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

    /// <summary>Zero-allocation struct enumerator over a row's cells.</summary>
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
                if ((uint)_index >= (uint)_row.Count)
                {
                    ThrowEnumeratorInvalid();
                }

                return _row[_index];
            }
        }

        readonly object? IEnumerator.Current => Current;

        /// <summary>Advances the enumerator to the next cell.</summary>
        public bool MoveNext()
        {
            var next = _index + 1;
            if (next < _row.Count)
            {
                _index = next;
                return true;
            }

            _index = _row.Count;
            return false;
        }

        void IEnumerator.Reset()
        {
            throw new NotSupportedException();
        }

        /// <summary>No-op.</summary>
        public readonly void Dispose()
        {
        }

        [DoesNotReturn]
        private static void ThrowEnumeratorInvalid()
        {
            throw new InvalidOperationException(
                "Enumeration has not started or has already finished.");
        }
    }
}
