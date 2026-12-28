// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.LinearAlgebra;

#pragma warning disable CA2225 // Operator overloads have named alternates

/// <summary>
/// A pair of zero-based row and column coordinates used to index into a
/// <see cref="NumericMatrix{T}"/> or <see cref="ReadOnlyNumericMatrix{T}"/>.
/// </summary>
public readonly record struct MatrixIndex
{
    /// <summary>The origin (0, 0).</summary>
    public static readonly MatrixIndex Zero;

    /// <summary>Creates a matrix index with the given <paramref name="row"/> and <paramref name="column"/>.</summary>
    public MatrixIndex(int row, int column)
    {
        Row = row;
        Column = column;
    }

    /// <summary>Gets the zero-based row.</summary>
    public int Row { get; }

    /// <summary>Gets the zero-based column.</summary>
    public int Column { get; }

    /// <summary>Deconstructs the index into its row and column components.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void Deconstruct(out int row, out int column)
    {
        row = Row;
        column = Column;
    }

    /// <summary>Implicitly converts from a <c>(row, column)</c> tuple.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator MatrixIndex(ValueTuple<int, int> value)
    {
        return new MatrixIndex(value.Item1, value.Item2);
    }

    /// <summary>Implicitly converts to a <c>(row, column)</c> tuple.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator ValueTuple<int, int>(MatrixIndex value)
    {
        return (value.Row, value.Column);
    }
}
