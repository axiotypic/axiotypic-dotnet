// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>Elementwise sums and products that repeat an operand along each dimension where its length is one.</summary>
/// <remarks>Each row of a result uses either a whole row of an operand or one element of it.</remarks>
internal static class BroadcastKernels
{
    // A call to TensorPrimitives costs more than it saves on a shorter row. BroadcastBenchmarks measures both sides of
    // this limit.
    private const int MinimumVectorWidth = 4;

    /// <summary>Writes the sum or product of both operands.</summary>
    internal static void Evaluate<T>(Variable node, ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> destination)
        where T : struct, IFloatingPointIeee754<T>
    {
        var product = node.Kind == Operation.Multiply;
        var (rows, width) = Shape(node);
        var (leftRow, leftColumn) = Steps(node.Left!, rows);
        var (rightRow, rightColumn) = Steps(node.Right!, rows);
        for (var i = 0; i < rows; i++)
        {
            var a = i * leftRow;
            var b = i * rightRow;
            var result = destination.Slice(i * width, width);
            if (width < MinimumVectorWidth)
            {
                for (var j = 0; j < result.Length; j++)
                {
                    result[j] = product ? left[a] * right[b] : left[a] + right[b];
                    a += leftColumn;
                    b += rightColumn;
                }
            }
            else if (leftColumn == 0)
            {
                Combine(product, right.Slice(b, width), left[a], result);
            }
            else if (rightColumn == 0)
            {
                Combine(product, left.Slice(a, width), right[b], result);
            }
            else if (product)
            {
                TensorPrimitives.Multiply(left.Slice(a, width), right.Slice(b, width), result);
            }
            else
            {
                TensorPrimitives.Add(left.Slice(a, width), right.Slice(b, width), result);
            }
        }
    }

    /// <summary>
    /// Adds the derivative of each element of a result, times a factor, to the gradient of the operand element that it
    /// came from. An operand element that the result repeats collects a sum.
    /// </summary>
    /// <param name="node">The sum or product.</param>
    /// <param name="derivative">The derivative of each element of the result.</param>
    /// <param name="operand">The operand to differentiate by.</param>
    /// <param name="gradient">The gradient of that operand.</param>
    /// <param name="other">The other operand of a product, or null for a sum.</param>
    /// <param name="factor">The values of the other operand of a product, or a single one for a sum.</param>
    internal static void Accumulate<T>(Variable node, ReadOnlySpan<T> derivative, Variable operand, Span<T> gradient,
        Variable? other, ReadOnlySpan<T> factor) where T : struct, IFloatingPointIeee754<T>
    {
        var (rows, width) = Shape(node);
        var (operandRow, operandColumn) = Steps(operand, rows);
        var (factorRow, factorColumn) = other is null ? (0, 0) : Steps(other, rows);
        for (var i = 0; i < rows; i++)
        {
            var a = i * operandRow;
            var b = i * factorRow;
            var d = derivative.Slice(i * width, width);
            if (width < MinimumVectorWidth)
            {
                foreach (var value in d)
                {
                    gradient[a] += value * factor[b];
                    a += operandColumn;
                    b += factorColumn;
                }
            }
            else if (operandColumn == 0)
            {
                gradient[a] += factorColumn == 0
                    ? TensorPrimitives.Sum(d) * factor[b]
                    : TensorPrimitives.Dot(d, factor.Slice(b, width));
            }
            else
            {
                var target = gradient.Slice(a, width);
                if (factorColumn == 0)
                {
                    TensorPrimitives.MultiplyAdd(d, factor[b], target, target);
                }
                else
                {
                    TensorPrimitives.MultiplyAdd(d, factor.Slice(b, width), target, target);
                }
            }
        }
    }

    private static void Combine<T>(bool product, ReadOnlySpan<T> values, T repeated, Span<T> destination)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (product)
        {
            TensorPrimitives.Multiply(values, repeated, destination);
        }
        else
        {
            TensorPrimitives.Add(values, repeated, destination);
        }
    }

    // Treats a result as one long row if each operand has either the same shape or a single element.
    private static (int Rows, int Width) Shape(Variable node) =>
        IsUniform(node, node.Left!) && IsUniform(node, node.Right!) ? (1, node.Length) : (node.Rows, node.Columns);

    private static bool IsUniform(Variable node, Variable operand) =>
        operand.Length == node.Length || operand.Length == 1;

    // The distances in an operand between the elements for adjacent rows and for adjacent columns of a result. Zero
    // repeats an element.
    private static (int Row, int Column) Steps(Variable operand, int rows) =>
        (operand.Rows == 1 ? 0 : operand.Columns, (rows == 1 ? operand.Length : operand.Columns) == 1 ? 0 : 1);
}
