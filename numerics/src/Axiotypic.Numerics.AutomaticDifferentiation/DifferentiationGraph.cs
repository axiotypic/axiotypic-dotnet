// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>Builds an explicit, fixed-shape graph. Compile once and supply fresh data on each evaluation.</summary>
/// <remarks>
/// Every method that takes a matrix throws an <see cref="ArgumentNullException"/> if it is null and an
/// <see cref="ArgumentException"/> if it belongs to another graph. Every method that adds a matrix throws an
/// <see cref="OverflowException"/> if its element count, or that of all inputs or parameters together, exceeds
/// <see cref="int.MaxValue"/>. A graph is not safe to change from several threads.
/// </remarks>
public sealed class DifferentiationGraph
{
    // Variables refer to this rather than to the graph, so a plan does not keep nodes that it does not need.
    private readonly object _owner = new();
    private readonly List<Variable> _nodes = [];
    private int _inputLength;
    private int _parameterLength;

    /// <summary>Reserves a row-major block in the input buffer, in declaration order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive.</exception>
    public Slot Input(int rows, int columns) => Reserve(Operation.Input, rows, columns, ref _inputLength);

    /// <summary>Reserves a row-major parameter block. Reuse the returned slot to tie weights.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive.</exception>
    public Slot Parameter(int rows, int columns) => Reserve(Operation.Parameter, rows, columns, ref _parameterLength);

    /// <summary>Adds two matrices, broadcasting any dimension of length one.</summary>
    /// <exception cref="ArgumentException">The shapes do not broadcast.</exception>
    public Variable Add(Variable left, Variable right) => Elementwise(Operation.Add, Check(left), Check(right));

    /// <summary>Multiplies element by element, broadcasting any dimension of length one.</summary>
    /// <exception cref="ArgumentException">The shapes do not broadcast.</exception>
    public Variable Multiply(Variable left, Variable right) =>
        Elementwise(Operation.Multiply, Check(left), Check(right));

    /// <summary>Returns the matrix product. Both operands can depend on parameters.</summary>
    /// <exception cref="ArgumentException">The inner dimensions differ.</exception>
    public Variable MatMul(Variable left, Variable right)
    {
        Check(left);
        Check(right);
        if (left.Columns != right.Rows)
        {
            throw new ArgumentException("The inner dimensions must agree.", nameof(right));
        }

        return Append(Operation.MatMul, left.Rows, right.Columns, left, right);
    }

    /// <summary>Applies the rectified linear unit. Its derivative at zero is defined as zero.</summary>
    public Variable Relu(Variable value)
    {
        Check(value);
        return Append(Operation.Relu, value.Rows, value.Columns, value);
    }

    /// <summary>Sums all entries into a 1 by 1 matrix.</summary>
    public Variable Sum(Variable value)
    {
        Check(value);
        return Append(Operation.Sum, 1, 1, value);
    }

    /// <summary>Copies the specified zero-based rows in order. Repeated indices accumulate in reverse.</summary>
    /// <remarks>The graph keeps its own copy of the indices.</remarks>
    /// <exception cref="ArgumentException">There are no indices.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An index is not a row of the matrix.</exception>
    public Variable GatherRows(Variable value, ReadOnlySpan<int> indices)
    {
        Check(value);
        if (indices.IsEmpty)
        {
            throw new ArgumentException("Select at least one row.", nameof(indices));
        }

        // Check the copy that the graph keeps, in case another thread changes the caller's buffer.
        var picked = indices.ToArray();
        foreach (var row in picked)
        {
            if (row < 0 || row >= value.Rows)
            {
                throw new ArgumentOutOfRangeException(nameof(indices), "A row is outside the matrix.");
            }
        }

        return Append(Operation.GatherRows, indices.Length, value.Columns, value, indices: picked);
    }

    /// <summary>Freezes the current slots and the operations needed for one output in float or double precision.</summary>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is neither float nor double.</exception>
    /// <exception cref="OverflowException">The workspace would exceed <see cref="int.MaxValue"/> elements.</exception>
    public DifferentiationPlan<T> Compile<T>(Variable output) where T : struct, IFloatingPointIeee754<T>
    {
        Check(output);
        if (typeof(T) != typeof(double) && typeof(T) != typeof(float))
        {
            throw new NotSupportedException("Use float or double precision.");
        }

        var layout = new WorkspaceLayout(_nodes, output, _inputLength, _parameterLength);
        return new DifferentiationPlan<T>(layout, _inputLength, _parameterLength);
    }

    private Slot Reserve(Operation kind, int rows, int columns, ref int length)
    {
        var slot = new Slot(_owner, _nodes.Count, kind, rows, columns, length);
        length = checked(length + slot.Length);
        _nodes.Add(slot);
        return slot;
    }

    private Variable Elementwise(Operation kind, Variable left, Variable right)
    {
        if (!Compatible(left.Rows, right.Rows) || !Compatible(left.Columns, right.Columns))
        {
            throw new ArgumentException("Each dimension must match or have length one.", nameof(right));
        }

        return Append(kind, Math.Max(left.Rows, right.Rows), Math.Max(left.Columns, right.Columns), left, right);

        static bool Compatible(int a, int b) => a == b || a == 1 || b == 1;
    }

    private Variable Append(Operation kind, int rows, int columns, Variable left, Variable? right = null,
        int[]? indices = null)
    {
        var node = new Variable(_owner, _nodes.Count, kind, rows, columns, left, right, indices);
        _nodes.Add(node);
        return node;
    }

    private Variable Check(Variable value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(value, name);
        if (value.Owner != _owner)
        {
            throw new ArgumentException("The variable belongs to another graph.", name);
        }

        return value;
    }
}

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

/// <summary>An input or parameter. Its gradient occupies the same block in the corresponding gradient buffer.</summary>
public sealed class Slot : Variable
{
    internal Slot(object owner, int id, Operation kind, int rows, int columns, int offset)
        : base(owner, id, kind, rows, columns) => Offset = offset;

    /// <summary>Zero-based offset in the input or parameter buffer, in elements.</summary>
    public int Offset { get; }
}

internal enum Operation
{
    Input,
    Parameter,
    Add,
    Multiply,
    MatMul,
    Relu,
    Sum,
    GatherRows,
}
