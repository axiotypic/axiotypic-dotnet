// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Chooses between a <see cref="TensorPrimitives"/> kernel and a scalar loop by span length.</summary>
/// <remarks>
/// Both paths give the same result, so the choice affects only speed. The arithmetic kernels broadcast an
/// operand of length one. A sum into a target of length one runs in element order, as a scalar loop would.
/// </remarks>
internal static class VectorKernels
{
    /// <summary>The shortest span for which a TensorPrimitives call is faster than a scalar loop.</summary>
    public const int MinimumLength = 16;

    /// <summary>Writes x + y.</summary>
    public static void Add(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            var (sx, sy) = (Stride(x), Stride(y));
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = x[i * sx] + y[i * sy];
            }
        }
        else if (x.Length == 1)
        {
            // Addition commutes exactly.
            PinnedPrimitives.Add(y, x[0], destination);
        }
        else if (y.Length == 1)
        {
            PinnedPrimitives.Add(x, y[0], destination);
        }
        else
        {
            PinnedPrimitives.Add(x, y, destination);
        }
    }

    /// <summary>Writes x − y.</summary>
    public static void Subtract(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            var (sx, sy) = (Stride(x), Stride(y));
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = x[i * sx] - y[i * sy];
            }
        }
        else if (x.Length == 1)
        {
            PinnedPrimitives.Subtract(x[0], y, destination);
        }
        else if (y.Length == 1)
        {
            PinnedPrimitives.Subtract(x, y[0], destination);
        }
        else
        {
            PinnedPrimitives.Subtract(x, y, destination);
        }
    }

    /// <summary>Writes x × y.</summary>
    public static void Multiply(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            var (sx, sy) = (Stride(x), Stride(y));
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = x[i * sx] * y[i * sy];
            }
        }
        else if (x.Length == 1)
        {
            // Multiplication commutes exactly.
            PinnedPrimitives.Multiply(y, x[0], destination);
        }
        else if (y.Length == 1)
        {
            PinnedPrimitives.Multiply(x, y[0], destination);
        }
        else
        {
            PinnedPrimitives.Multiply(x, y, destination);
        }
    }

    /// <summary>Writes x ÷ y.</summary>
    public static void Divide(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            var (sx, sy) = (Stride(x), Stride(y));
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = x[i * sx] / y[i * sy];
            }
        }
        else if (x.Length == 1)
        {
            PinnedPrimitives.Divide(x[0], y, destination);
        }
        else if (y.Length == 1)
        {
            PinnedPrimitives.Divide(x, y[0], destination);
        }
        else
        {
            PinnedPrimitives.Divide(x, y, destination);
        }
    }

    /// <summary>Writes the larger or smaller value of each pair, including the sign of a zero.</summary>
    public static void Extremum(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> destination, bool maximum)
    {
        var (sx, sy) = (Stride(x), Stride(y));
        for (var i = 0; i < destination.Length; i++)
        {
            var left = x[i * sx];
            var right = y[i * sy];
            destination[i] = maximum ? Math.Max(left, right) : Math.Min(left, right);
        }
    }

    /// <summary>Adds each weight to the selected operand, or half to each at a tie.</summary>
    public static void AccumulateExtremumDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> x,
        ReadOnlySpan<double> y, ReadOnlySpan<double> output, Span<double> dx, Span<double> dy)
    {
        // Both operands can be the same node. Splitting a tiny weight and adding the halves back can lose it.
        if (dx == dy)
        {
            Accumulate(dx, upstream);
            return;
        }

        var (sx, sy) = (Stride(x), Stride(y));
        for (var i = 0; i < upstream.Length; i++)
        {
            var left = x[i * sx];
            var right = y[i * sy];
            var weight = left == right ? 0.5 * upstream[i] : upstream[i];
            if (!dx.IsEmpty && left == output[i])
            {
                dx[i * sx] += weight;
            }

            if (!dy.IsEmpty && right == output[i])
            {
                dy[i * sy] += weight;
            }
        }
    }

    /// <summary>Writes −x.</summary>
    public static void Negate(ReadOnlySpan<double> x, Span<double> destination)
    {
        if (destination.Length < MinimumLength)
        {
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = -x[i];
            }
        }
        else
        {
            PinnedPrimitives.Negate(x, destination);
        }
    }

    /// <summary>Adds each upstream value to the target, or every upstream value in turn to a single target.</summary>
    public static void Accumulate(Span<double> target, ReadOnlySpan<double> upstream)
    {
        if (target.Length == 1 && upstream.Length != 1)
        {
            var sum = target[0];
            foreach (var value in upstream)
            {
                sum += value;
            }

            target[0] = sum;
        }
        else
        {
            Add(target, upstream, target);
        }
    }

    /// <summary>Subtracts each upstream value from the target, or every upstream value in turn from a single target.</summary>
    public static void AccumulateNegated(Span<double> target, ReadOnlySpan<double> upstream)
    {
        if (target.Length == 1 && upstream.Length != 1)
        {
            var sum = target[0];
            foreach (var value in upstream)
            {
                sum -= value;
            }

            target[0] = sum;
        }
        else
        {
            Subtract(target, upstream, target);
        }
    }

    /// <summary>Adds upstream × factor to the target, rounding the product before the sum.</summary>
    public static void AccumulateProduct(Span<double> target, ReadOnlySpan<double> upstream, ReadOnlySpan<double> factor)
    {
        var sf = Stride(factor);
        if (target.Length == 1 && upstream.Length != 1)
        {
            var sum = target[0];
            for (var i = 0; i < upstream.Length; i++)
            {
                sum += upstream[i] * factor[i * sf];
            }

            target[0] = sum;
        }
        else if (target.Length < MinimumLength)
        {
            for (var i = 0; i < target.Length; i++)
            {
                target[i] += upstream[i] * factor[i * sf];
            }
        }
        else if (factor.Length == 1)
        {
            // MultiplyAdd rounds the product, unlike FusedMultiplyAdd.
            PinnedPrimitives.MultiplyAdd(upstream, factor[0], target, target);
        }
        else
        {
            PinnedPrimitives.MultiplyAdd(upstream, factor, target, target);
        }
    }

    /// <summary>Writes the product of a matrix stored by column and a vector with one value per column.</summary>
    /// <remarks>
    /// Each row sums its terms in column order with fused multiply-adds. The stride is the distance between columns.
    /// It exceeds the length of the destination when the caller wants only some of the rows. The columns then start at
    /// the first of them.
    /// </remarks>
    public static void MultiplyByColumns(ReadOnlySpan<double> columns, int stride, ReadOnlySpan<double> vector,
        Span<double> destination)
    {
        var rows = destination.Length;
        if (rows < MinimumLength)
        {
            for (var i = 0; i < rows; i++)
            {
                var sum = columns[i] * vector[0];
                for (var j = 1; j < vector.Length; j++)
                {
                    sum = Math.FusedMultiplyAdd(columns[(j * stride) + i], vector[j], sum);
                }

                destination[i] = sum;
            }

            return;
        }

        PinnedPrimitives.Multiply(columns[..rows], vector[0], destination);
        for (var j = 1; j < vector.Length; j++)
        {
            PinnedPrimitives.FusedMultiplyAdd(columns.Slice(j * stride, rows), vector[j], destination, destination);
        }
    }

    private static int Stride(ReadOnlySpan<double> values) => values.Length == 1 ? 0 : 1;

    /// <summary>Returns whether every value is finite. An empty span passes.</summary>
    /// <remarks>
    /// <see cref="TensorPrimitives.IsFiniteAll{T}(ReadOnlySpan{T})"/> returns false for an empty span.
    /// </remarks>
    public static bool AllFinite(ReadOnlySpan<double> values)
    {
        if (values.Length >= MinimumLength)
        {
            return TensorPrimitives.IsFiniteAll(values);
        }

        foreach (var value in values)
        {
            if (!double.IsFinite(value))
            {
                return false;
            }
        }

        return true;
    }
}
