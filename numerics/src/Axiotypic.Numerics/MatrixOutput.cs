// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>Validate rank-two destinations and reject aliasing before the first write.</summary>
internal static class MatrixOutput
{
    internal static void Validate<T>(in TensorSpan<T> destination, int rows, int columns) where T : struct
    {
        if (destination.Rank != 2 || destination.Lengths[0] != rows || destination.Lengths[1] != columns)
        {
            throw new NumericsArgumentException("The destination must have the result shape.", nameof(destination));
        }

        TensorViews.ValidateDestination(destination);
    }

    internal static bool Identical<T>(in ReadOnlyTensorSpan<T> input, in TensorSpan<T> destination) where T : struct =>
        input.Lengths.SequenceEqual(destination.Lengths) && input.Strides.SequenceEqual(destination.Strides)
        && (input.IsEmpty || Unsafe.AreSame(in input[0, 0], in destination[0, 0]));

    internal static void Disjoint<T, U>(in ReadOnlyTensorSpan<T> input, Span<U> destination)
        where T : struct where U : struct
    {
        if (!destination.IsEmpty)
        {
            Disjoint(input, new TensorSpan<U>(destination, [destination.Length, 1]));
        }
    }

    internal static void Disjoint<T, U>(in ReadOnlyTensorSpan<T> input, in TensorSpan<U> destination)
        where T : struct where U : struct
    {
        if (input.IsEmpty || destination.IsEmpty)
        {
            return;
        }

        var x = new Cursor(input.Lengths, input.Strides);
        var y = new Cursor(destination.Lengths, destination.Strides);
        if (Before(in input[x.LastRow, x.LastColumn], in destination[y.Row, y.Column])
            || Before(in destination[y.LastRow, y.LastColumn], in input[x.Row, x.Column]))
        {
            return;
        }

        // A shared envelope need not mean shared elements, e.g. two blocks
        // from the same padded matrix. Merge the two address-ordered walks.
        do
        {
            ref readonly var a = ref input[x.Row, x.Column];
            ref readonly var b = ref destination[y.Row, y.Column];
            if (Before(in a, in b))
            {
                if (!x.Advance())
                {
                    return;
                }
            }
            else if (Before(in b, in a))
            {
                if (!y.Advance())
                {
                    return;
                }
            }
            else
            {
                throw new NumericsArgumentException("The destination overlaps an input.", nameof(destination));
            }
        }
        while (true);
    }

    internal static bool Before<T, U>(in T a, in U b) where T : struct where U : struct
    {
        // Compare managed references, including partial overlaps across element types.
        // Only addresses are used, never read or write through the byte references.
        unsafe
        {
            ref var first = ref Unsafe.As<T, byte>(ref Unsafe.AsRef(in a));
            ref var second = ref Unsafe.As<U, byte>(ref Unsafe.AsRef(in b));
            return Unsafe.IsAddressLessThan(in Unsafe.Add(ref first, Unsafe.SizeOf<T>() - 1), in second);
        }
    }

    private struct Cursor
    {
        private readonly bool _rowsFirst;
        private readonly int _rowStep;
        private readonly int _columnStep;
        private readonly int _startRow;
        private readonly int _startColumn;
        internal readonly int LastRow;
        internal readonly int LastColumn;
        internal int Row;
        internal int Column;

        internal Cursor(ReadOnlySpan<nint> lengths, ReadOnlySpan<nint> strides)
        {
            var r = strides[0] == 0 ? 0 : checked((int)lengths[0]) - 1;
            var c = strides[1] == 0 ? 0 : checked((int)lengths[1]) - 1;
            _rowsFirst = Math.Abs(strides[0]) < Math.Abs(strides[1]);
            _rowStep = strides[0] < 0 ? -1 : 1;
            _columnStep = strides[1] < 0 ? -1 : 1;
            Row = _startRow = _rowStep < 0 ? r : 0;
            Column = _startColumn = _columnStep < 0 ? c : 0;
            LastRow = r - Row;
            LastColumn = c - Column;
        }

        internal bool Advance()
        {
            if (_rowsFirst && Row != LastRow)
            {
                Row += _rowStep;
            }
            else if (Column != LastColumn)
            {
                Column += _columnStep;
                if (_rowsFirst)
                {
                    Row = _startRow;
                }
            }
            else if (Row != LastRow)
            {
                Row += _rowStep;
                Column = _startColumn;
            }
            else
            {
                return false;
            }

            return true;
        }
    }
}
