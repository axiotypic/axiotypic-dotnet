// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>Validate rank-two destinations and reject aliasing before the first write.</summary>
/// <remarks>An exception names the argument that the caller passes as the destination.</remarks>
internal static class MatrixOutput
{
    internal static void Validate<T>(in TensorSpan<T> destination, int rows, int columns,
        [CallerArgumentExpression(nameof(destination))] string? name = null) where T : struct
    {
        if (destination.Rank != 2 || destination.Lengths[0] != rows || destination.Lengths[1] != columns)
        {
            throw new NumericsArgumentException("The destination must have the result shape.", name);
        }

        TensorViews.ValidateDestination(destination, name);
    }

    internal static bool Identical<T>(in ReadOnlyTensorSpan<T> input, in TensorSpan<T> destination) where T : struct =>
        input.Lengths.SequenceEqual(destination.Lengths) && input.Strides.SequenceEqual(destination.Strides)
        && (input.IsEmpty || Unsafe.AreSame(in input[0, 0], in destination[0, 0]));

    internal static void Disjoint<T, U>(in ReadOnlyTensorSpan<T> input, Span<U> destination,
        [CallerArgumentExpression(nameof(destination))] string? name = null)
        where T : struct where U : struct
    {
        if (!destination.IsEmpty)
        {
            Disjoint(input, new TensorSpan<U>(destination, [destination.Length, 1]), name);
        }
    }

    internal static void Disjoint<T, U>(in ReadOnlyTensorSpan<T> input, in TensorSpan<U> destination,
        [CallerArgumentExpression(nameof(destination))] string? name = null)
        where T : struct where U : struct
    {
        if (input.IsEmpty || destination.IsEmpty)
        {
            return;
        }

        var x = new Cursor(input.Lengths, input.Strides);
        var y = new Cursor(destination.Lengths, destination.Strides);
        if (Before(in input[x.LastRow, x.LastColumn], in destination[0, 0])
            || Before(in destination[y.LastRow, y.LastColumn], in input[0, 0]))
        {
            return;
        }

        // A shared envelope need not mean shared elements, e.g. two blocks
        // from the same padded matrix. Merge the two address-ordered walks.
        do
        {
            ref readonly var a = ref input[x.Row, x.Column];
            ref readonly var b = ref destination[y.Row, y.Column];
            var order = SpanViews.CompareStorage(in a, in b);
            if (order < 0)
            {
                if (!x.Advance())
                {
                    return;
                }
            }
            else if (order > 0)
            {
                if (!y.Advance())
                {
                    return;
                }
            }
            else
            {
                throw new NumericsArgumentException("The destination overlaps an input.", name);
            }
        }
        while (true);
    }

    // Use only to rule out overlap. A collection between two calls can reverse the order of disjoint arrays.
    internal static bool Before<T, U>(in T a, in U b)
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
        internal readonly int LastRow;
        internal readonly int LastColumn;
        internal int Row;
        internal int Column;

        internal Cursor(ReadOnlySpan<nint> lengths, ReadOnlySpan<nint> strides)
        {
            // A dimension with stride zero repeats the same addresses. A tensor span has no negative strides.
            LastRow = strides[0] == 0 ? 0 : checked((int)lengths[0]) - 1;
            LastColumn = strides[1] == 0 ? 0 : checked((int)lengths[1]) - 1;
            _rowsFirst = strides[0] < strides[1];
        }

        internal bool Advance()
        {
            if (_rowsFirst && Row != LastRow)
            {
                Row++;
            }
            else if (Column != LastColumn)
            {
                Column++;
                if (_rowsFirst)
                {
                    Row = 0;
                }
            }
            else if (Row != LastRow)
            {
                Row++;
                Column = 0;
            }
            else
            {
                return false;
            }

            return true;
        }
    }
}
