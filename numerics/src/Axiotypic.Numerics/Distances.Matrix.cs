// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

public static partial class Distances
{
    /// <summary>Returns the number of distinct pairs of rows.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
    /// <exception cref="OverflowException">There are more than 65,536 rows.</exception>
    public static int CondensedLength(int rowCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
        return checked((int)((long)rowCount * (rowCount - 1) / 2));
    }

    /// <summary>Returns the strict upper triangle of pairwise row distances in row-major order.</summary>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two or has empty
    /// rows.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The metric is not a named one.</exception>
    /// <exception cref="OverflowException">There are more than 65,536 rows.</exception>
    public static double[] Pairwise<T>(in ReadOnlyTensorSpan<T> observations,
        DistanceMetric metric = DistanceMetric.Euclidean)
        where T : struct, INumberBase<T>
    {
        ValidateMetric(metric);
        MatrixLanes<T>.Validate(observations);
        var result = new double[CondensedLength(checked((int)observations.Lengths[0]))];
        Pairwise(observations, result, metric);
        return result;
    }

    /// <summary>
    /// Writes the strict upper triangle in row-major order to a non-overlapping destination.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two or has empty rows, or the
    /// destination is too short or overlaps it.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The metric is not a named one.</exception>
    /// <exception cref="OverflowException">There are more than 65,536 rows.</exception>
    public static void Pairwise<T>(in ReadOnlyTensorSpan<T> observations, Span<double> destination,
        DistanceMetric metric = DistanceMetric.Euclidean)
        where T : struct, INumberBase<T>
    {
        ComputeRows(observations, observations, destination, metric, triangular: true);
    }

    /// <summary>
    /// Writes distances between rows of x and y in row-major order. The destination must not overlap either input.
    /// </summary>
    /// <exception cref="NumericsArgumentException">A tensor does not have rank two or has empty rows, the two have
    /// different numbers of columns, or the destination is too short or overlaps an input.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The metric is not a named one.</exception>
    /// <exception cref="OverflowException">There are more than <see cref="int.MaxValue"/> pairs.</exception>
    public static void Cross<T>(in ReadOnlyTensorSpan<T> x, in ReadOnlyTensorSpan<T> y, Span<double> destination,
        DistanceMetric metric = DistanceMetric.Euclidean)
        where T : struct, INumberBase<T>
    {
        ComputeRows(x, y, destination, metric, triangular: false);
    }

    private static void ComputeRows<T>(in ReadOnlyTensorSpan<T> x, in ReadOnlyTensorSpan<T> y,
        Span<double> destination, DistanceMetric metric, bool triangular,
        [CallerArgumentExpression(nameof(x))] string? name = null)
        where T : struct, INumberBase<T>
    {
        ValidateMetric(metric);
        // The angle metrics prepare each row once. The others read a row of y for each row of x.
        var isAngle = metric is DistanceMetric.Cosine or DistanceMetric.Correlation;
        using var a = new MatrixLanes<T>(x, reread: false, name);
        using var b = new MatrixLanes<T>(y, reread: !isAngle);
        if (a.Length != b.Length)
        {
            throw new NumericsArgumentException("The matrices must have the same number of columns.", nameof(y));
        }

        var required = triangular ? CondensedLength(a.Count) : checked(a.Count * b.Count);
        ValidateLength(destination, required);
        if (required == 0)
        {
            return;
        }

        GuardMatrix.EnsureNoOverlap(x, destination[..required]);
        if (!triangular)
        {
            GuardMatrix.EnsureNoOverlap(y, destination[..required]);
        }

        if (isAngle && required > 1 && TryComputeAngles(a, b, destination, metric, triangular))
        {
            return;
        }

        var index = 0;
        for (var i = 0; i < a.Count; i++)
        {
            var row = a.Get(i);
            for (var j = triangular ? i + 1 : 0; j < b.Count; j++)
            {
                destination[index++] = Compute(row, b.Get(j), metric);
            }
        }
    }

    // For cosine and correlation, scaling and centering are properties of a row, independent of its
    // partner. Store the squared length after the row to keep the same arithmetic as the span kernels.
    private static bool TryComputeAngles<T>(in MatrixLanes<T> a, in MatrixLanes<T> b, Span<double> destination,
        DistanceMetric metric, bool triangular) where T : struct, INumberBase<T>
    {
        // Limit the pooled workspace to 8 MiB. Very wide inputs can still use the pair-at-a-time path.
        var needed = (a.Count + (triangular ? 0L : b.Count)) * (a.Length + 1L);
        if (needed > MatrixLanes<T>.MaxCopiedElements)
        {
            return false;
        }

        var width = a.Length + 1;
        var buffer = ArrayPool<double>.Shared.Rent((int)needed);
        try
        {
            var x = buffer.AsSpan(0, a.Count * width);
            var y = triangular ? x : buffer.AsSpan(x.Length, b.Count * width);
            PrepareRows(a, x, metric);
            if (!triangular)
            {
                PrepareRows(b, y, metric);
            }

            var index = 0;
            for (var i = 0; i < a.Count; i++)
            {
                var left = x.Slice(i * width, width);
                for (var j = triangular ? i + 1 : 0; j < b.Count; j++)
                {
                    var right = y.Slice(j * width, width);
                    double dot = 0;
                    for (var k = 0; k < width - 1; k++)
                    {
                        dot += left[k] * right[k];
                    }

                    destination[index++] = 1 - Math.Clamp(dot / Math.Sqrt(left[^1] * right[^1]), -1, 1);
                }
            }

            return true;
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    private static void PrepareRows<T>(in MatrixLanes<T> matrix, Span<double> output, DistanceMetric metric)
        where T : struct, INumberBase<T>
    {
        var index = 0;
        for (var i = 0; i < matrix.Count; i++)
        {
            var row = matrix.Get(i);
            var center = new SampleCenter<T, double>(row, aboutZero: metric == DistanceMetric.Cosine);
            double squares = 0;
            foreach (var item in row)
            {
                var value = center.GetDeviation(item);
                output[index++] = value;
                squares += value * value;
            }

            output[index++] = metric == DistanceMetric.Correlation && center.IsConstant ? double.NaN : squares;
        }
    }

    /// <summary>Expands a condensed vector into a row-major symmetric matrix with a zero diagonal.</summary>
    /// <exception cref="NumericsArgumentException">The input length is not a number of pairs, or the destination is
    /// too short or overlaps the input.</exception>
    /// <exception cref="OverflowException">There are more than 46,340 rows.</exception>
    public static void ToSquare(ReadOnlySpan<double> condensed, Span<double> destination)
    {
        var n = RowCount(condensed, nameof(condensed));
        var required = checked(n * n);
        ValidateLength(destination, required);
        if (condensed.Overlaps(destination[..required]))
        {
            throw new NumericsArgumentException("The buffers must not overlap.", nameof(destination));
        }

        var index = 0;
        for (var i = 0; i < n; i++)
        {
            destination[i * n + i] = 0;
            for (var j = i + 1; j < n; j++)
            {
                destination[i * n + j] = destination[j * n + i] = condensed[index++];
            }
        }
    }

    /// <summary>
    /// Writes the strict upper triangle of a symmetric, zero-diagonal matrix to a non-overlapping destination.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The matrix is not square and symmetric with a zero diagonal, or the
    /// destination is too short or overlaps it.</exception>
    public static void ToCondensed(in ReadOnlyTensorSpan<double> square, Span<double> destination)
    {
        MatrixLanes<double>.Validate(square);
        var n = checked((int)square.Lengths[0]);
        if (square.Lengths[1] != n)
        {
            throw new NumericsArgumentException("The matrix must be square.", nameof(square));
        }

        var required = CondensedLength(n);
        ValidateLength(destination, required);
        GuardMatrix.EnsureNoOverlap(square, destination[..required]);
        var index = 0;
        for (var i = 0; i < n; i++)
        {
            if (square[i, i] != 0)
            {
                throw new NumericsArgumentException("The diagonal must be zero.", nameof(square));
            }

            for (var j = i + 1; j < n; j++)
            {
                var value = square[i, j];
                if (!value.Equals(square[j, i]))
                {
                    throw new NumericsArgumentException("The matrix must be symmetric.", nameof(square));
                }

                destination[index++] = value;
            }
        }
    }

    internal static int RowCount(ReadOnlySpan<double> condensed, string name)
    {
        var n = (int)((1 + Math.Sqrt(1 + 8.0 * condensed.Length)) / 2);
        if (CondensedLength(n) != condensed.Length)
        {
            throw new NumericsArgumentException("The length must be a triangular number.", name);
        }

        return n;
    }

    private static void ValidateLength(Span<double> destination, int required)
    {
        if (destination.Length < required)
        {
            throw new NumericsArgumentException("The destination is too short.", nameof(destination));
        }
    }
}
