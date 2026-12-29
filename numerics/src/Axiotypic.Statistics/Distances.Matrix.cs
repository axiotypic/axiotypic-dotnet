// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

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
    /// <remarks>
    /// For n rows the condensed form stores <c>n(n - 1)/2</c> distances. For four rows the order is (0, 1), (0, 2),
    /// (0, 3), (1, 2), (1, 3), (2, 3). Each pair occurs once and no row is compared with itself.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The tensor does not have rank two or has empty
    /// rows.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The metric is not a named one.</exception>
    /// <exception cref="OverflowException">There are more than 65,536 rows.</exception>
    public static double[] Pairwise<T>(in ReadOnlyTensorSpan<T> observations,
        DistanceMetric metric = DistanceMetric.Euclidean)
        where T : struct, INumberBase<T> => Pairwise(observations, metric, default);

    internal static double[] Pairwise<T>(in ReadOnlyTensorSpan<T> observations,
        DistanceMetric metric, ClusteringCancellation cancellation)
        where T : struct, INumberBase<T>
    {
        ValidateMetric(metric);
        var length = CondensedLength(MatrixLanes<T>.Dimensions(observations).Rows);
        cancellation.ThrowIfCancellationRequested();
        var result = new double[length];
        ComputeRows(observations, observations, result, metric, triangular: true, cancellation);
        return result;
    }

    /// <summary>
    /// Writes the strict upper triangle in row-major order to a non-overlapping destination.
    /// </summary>
    /// <remarks>
    /// For n rows the condensed form stores <c>n(n - 1)/2</c> distances. For four rows the order is (0, 1), (0, 2),
    /// (0, 3), (1, 2), (1, 3), (2, 3). Each pair occurs once and no row is compared with itself.
    /// </remarks>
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
        ClusteringCancellation cancellation = default,
        [CallerArgumentExpression(nameof(x))] string? name = null)
        where T : struct, INumberBase<T>
    {
        ValidateMetric(metric);
        // A single value can occupy a whole broadcast row. Check that we need a copy before renting space for it.
        var first = MatrixLanes<T>.Dimensions(x, name);
        var second = triangular ? first : MatrixLanes<T>.Dimensions(y);
        if (first.Columns != second.Columns)
        {
            throw new NumericsArgumentException("The matrices must have the same number of columns.", nameof(y));
        }

        var required = triangular ? CondensedLength(first.Rows) : checked(first.Rows * second.Rows);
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

        // The angle metrics prepare each row once. The others read a row of y for each row of x.
        cancellation.ThrowIfCancellationRequested();
        var isAngle = metric is DistanceMetric.Cosine or DistanceMetric.Correlation;
        using var a = new MatrixLanes<T>(x, reread: false, name);
        using var b = new MatrixLanes<T>(y, reread: !isAngle);
        if (isAngle && required > 1 && TryComputeAngles(a, b, destination, required, metric, triangular, cancellation))
        {
            return;
        }

        if (!isAngle && CanUseLanes<T>(a.Count, b.Count, required, a.Length))
        {
            ComputeInLanes(a, b, destination, metric, triangular, cancellation);
            return;
        }

        // Limit a block of scalar pairs by the number of values too. Even one row can be very wide.
        var block = Math.Clamp(BlockValues / a.Length, 1, BlockRows);
        var index = 0;
        for (var i = 0; i < a.Count; i++)
        {
            var row = a.Get(i);
            for (var j = triangular ? i + 1 : 0; j < b.Count;)
            {
                cancellation.Start(ClusteringStep.DistanceBlock);
                var end = j + Math.Min(block, b.Count - j);
                for (; j < end; j++)
                {
                    destination[index++] = Compute(row, b.Get(j), metric);
                }
            }
        }
    }

    // For cosine and correlation, scaling and centering are properties of a row, independent of its
    // partner. Prepare the rows and their squared lengths with the same arithmetic as for a single pair.
    private static bool TryComputeAngles<T>(in MatrixLanes<T> a, in MatrixLanes<T> b, Span<double> destination,
        int pairs, DistanceMetric metric, bool triangular, ClusteringCancellation cancellation)
        where T : struct, INumberBase<T>
    {
        // Limit the pooled workspace to 8 MiB. Very wide inputs can still use the pair-at-a-time path.
        var needed = (a.Count + (triangular ? 0L : b.Count)) * (a.Length + 1L);
        if (needed > MatrixLanes<T>.MaxCopiedElements)
        {
            return false;
        }

        var length = a.Length;
        using var buffer = new PooledBuffer<double>((int)needed);
        var squares = buffer.Values[^(triangular ? a.Count : a.Count + b.Count)..];
        var squaresA = squares[..a.Count];
        var squaresB = triangular ? squaresA : squares[a.Count..];
        var x = buffer.Values[..(a.Count * length)];
        var y = triangular ? x : buffer.Values.Slice(x.Length, b.Count * length);
        PrepareRows(a, x, squaresA, metric, cancellation);
        if (!triangular)
        {
            PrepareRows(b, y, squaresB, metric, cancellation);
        }

        if (CanUseLanes<double>(a.Count, b.Count, pairs, length))
        {
            using var rowsA = new MatrixLanes<double>(new ReadOnlyTensorSpan<double>(x, [a.Count, length]), reread: true);
            using var rowsB = new MatrixLanes<double>(new ReadOnlyTensorSpan<double>(y, [b.Count, length]), reread: true);
            ComputeInLanes(rowsA, rowsB, destination, metric, triangular, cancellation, squaresA, squaresB);
            return true;
        }

        var block = Math.Clamp(BlockValues / length, 1, BlockRows);
        var index = 0;
        for (var i = 0; i < a.Count; i++)
        {
            var left = x.Slice(i * length, length);
            for (var j = triangular ? i + 1 : 0; j < b.Count;)
            {
                cancellation.Start(ClusteringStep.DistanceBlock);
                var end = j + Math.Min(block, b.Count - j);
                for (; j < end; j++)
                {
                    var right = y.Slice(j * length, length);
                    double dot = 0;
                    for (var k = 0; k < left.Length; k++)
                    {
                        dot += left[k] * right[k];
                    }

                    destination[index++] = FinishAngle(dot, squaresA[i], squaresB[j]);
                }
            }
        }

        return true;
    }

    private static void PrepareRows<T>(in MatrixLanes<T> matrix, Span<double> output, Span<double> squares,
        DistanceMetric metric, ClusteringCancellation cancellation) where T : struct, INumberBase<T>
    {
        var index = 0;
        for (var i = 0; i < matrix.Count; i++)
        {
            cancellation.Start(ClusteringStep.PrepareRow);
            var row = matrix.Get(i);
            var center = new SampleCenter<T, double>(row, aboutZero: metric == DistanceMetric.Cosine);
            double sum = 0;
            foreach (var item in row)
            {
                var value = center.GetDeviation(item);
                output[index++] = value;
                sum += value * value;
            }

            squares[i] = metric == DistanceMetric.Correlation && center.IsConstant ? double.NaN : sum;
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
    /// <remarks>Checks the entire matrix before writing the first distance.</remarks>
    /// <exception cref="NumericsArgumentException">The matrix must be nonempty, square and symmetric with a zero
    /// diagonal. The destination must have enough space and must not overlap the matrix.</exception>
    /// <exception cref="OverflowException">There are more than 65,536 rows.</exception>
    public static void ToCondensed(in ReadOnlyTensorSpan<double> square, Span<double> destination)
    {
        var (n, columns) = MatrixLanes<double>.Dimensions(square);
        if (columns != n)
        {
            throw new NumericsArgumentException("The matrix must be square.", nameof(square));
        }

        var required = CondensedLength(n);
        ValidateLength(destination, required);
        GuardMatrix.EnsureNoOverlap(square, destination[..required]);
        var stored = Matrix.TryGetStorage(square, false, out var values, out var rowStep, out var columnStep);
        for (var i = 0; i < n; i++)
        {
            if (square[i, i] != 0)
            {
                throw new NumericsArgumentException("The diagonal must be zero.", nameof(square));
            }

            for (var j = i + 1; j < n; j++)
            {
                var symmetric = stored
                    ? values[i * rowStep + j * columnStep].Equals(values[j * rowStep + i * columnStep])
                    : square[i, j].Equals(square[j, i]);
                if (!symmetric)
                {
                    throw new NumericsArgumentException("The matrix must be symmetric.", nameof(square));
                }
            }
        }

        for (var i = 0; i < n - 1; i++)
        {
            var count = n - i - 1;
            if (square.Strides[1] == 1)
            {
                square.GetSpan([i, i + 1], count).CopyTo(destination);
            }
            else
            {
                for (var j = 0; j < count; j++)
                {
                    var column = i + j + 1;
                    destination[j] = stored ? values[i * rowStep + column * columnStep] : square[i, column];
                }
            }

            destination = destination[count..];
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
