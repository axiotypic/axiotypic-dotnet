// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>A matrix in one differentiation graph. Graph construction stores no numeric values.</summary>
public class Variable
{
    internal Variable(object owner, int id, Operation kind, int rows, int columns, Variable? left = null,
        Variable? right = null, int[]? indices = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        Owner = owner;
        Id = id;
        Kind = kind;
        Rows = rows;
        Columns = columns;
        Length = checked(rows * columns);
        Left = left;
        Right = right;
        Indices = indices;
    }

    /// <summary>Number of rows, at least one.</summary>
    public int Rows { get; }

    /// <summary>Number of columns, at least one.</summary>
    public int Columns { get; }

    /// <summary>Number of elements, which is the product of the rows and columns.</summary>
    public int Length { get; }

    internal object Owner { get; }
    internal int Id { get; }
    internal Operation Kind { get; }
    internal Variable? Left { get; }
    internal Variable? Right { get; }
    internal int[]? Indices { get; }
}
