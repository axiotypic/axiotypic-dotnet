// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Numerics;

/// <summary>
/// A row-wise view over a <see cref="DataFrame"/>. Constructed via
/// <see cref="DataFrame.Rows"/>; iterating yields <see cref="DataFrameRow"/>
/// instances zero-allocation via the public struct enumerator.
/// </summary>
public readonly record struct DataFrameRowCollection : IReadOnlyList<DataFrameRow>
{
    private readonly DataFrame _df;

    internal DataFrameRowCollection(DataFrame df)
    {
        _df = df;
    }

    /// <summary>Gets the row at <paramref name="index"/>.</summary>
    public DataFrameRow this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return new(_df, index);
        }
    }

    /// <summary>Gets the number of rows in the frame (the length of column 0, or 0 when the frame has no columns).</summary>
    public int Count => _df is null || _df.Count == 0 ? 0 : _df[0].Length;

    /// <summary>
    /// Returns a struct enumerator over the rows of the data frame. A <c>foreach</c> loop on this type
    /// uses the struct directly, without allocating an enumerator object.
    /// </summary>
    public Enumerator GetEnumerator()
    {
        return new(this);
    }

    IEnumerator<DataFrameRow> IEnumerable<DataFrameRow>.GetEnumerator()
    {
        return GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>Zero-allocation struct enumerator over the rows of a frame.</summary>
    public struct Enumerator : IEnumerator<DataFrameRow>
    {
        private readonly DataFrameRowCollection _rows;
        private int _index;

        internal Enumerator(DataFrameRowCollection rows)
        {
            _rows = rows;
            _index = -1;
        }

        /// <summary>
        /// Gets the row at the enumerator's current position. Throws
        /// <see cref="InvalidOperationException"/> when accessed before
        /// the first <see cref="MoveNext"/> or after enumeration ends.
        /// </summary>
        public readonly DataFrameRow Current
        {
            get
            {
                if ((uint)_index >= (uint)_rows.Count)
                {
                    ThrowEnumeratorInvalid();
                }

                return _rows[_index];
            }
        }

        readonly object? IEnumerator.Current => Current;

        /// <summary>Advances the enumerator to the next row. Returns <see langword="false"/> at end.</summary>
        public bool MoveNext()
        {
            var next = _index + 1;
            if (next < _rows.Count)
            {
                _index = next;
                return true;
            }

            _index = _rows.Count;
            return false;
        }

        void IEnumerator.Reset()
        {
            throw new NotSupportedException();
        }

        /// <summary>No-op. The struct enumerator owns no resources.</summary>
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
