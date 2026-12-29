// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Computes one statistic along a chosen dimension of a multidimensional array (tensor) of rank one or higher.
/// </summary>
/// <remarks>
/// The destination holds one double per vector in row-major order of the remaining dimensions.
/// For a matrix, dimension zero reduces each column and one each row. A vector gives one result.
/// The written part of the destination must not overlap any input element. Extra space is untouched.
/// An invalid dimension throws <see cref="ArgumentOutOfRangeException"/>. A vector that is too short, a short
/// destination and an overlap throw <see cref="NumericsArgumentException"/>. A vector length or a number of results
/// above <see cref="int.MaxValue"/> throws <see cref="OverflowException"/>.
/// </remarks>
/// <example>
/// <code>
/// using System.Numerics.Tensors;
/// using Axiotypic.Statistics;
///
/// int[] data = [1, 2, 3, 5, 6, 7];
/// var matrix = new ReadOnlyTensorSpan&lt;int&gt;(data, [2, 3]);
/// double[] columns = new double[3];
/// double[] rows = new double[2];
/// TensorStatistics.Mean(matrix, 0, columns); // [3, 4, 5]
/// TensorStatistics.Mean(matrix, 1, rows);    // [2, 6]
/// </code>
/// </example>
public static class TensorStatistics
{
    // Reducing columns together reads each of them up to four times. That is slower than one copy of each if the table
    // does not fit in the cache, or if its rows are a multiple of this step apart, because they then compete for the
    // same places in the cache. A step of zero, which repeats one row, counts as a multiple.
    private const int MaxColumnValues = 1 << 21;
    private const int CompetingStep = 1024;

    /// <summary>Writes each vector's sum in double precision. Empty vectors sum to zero.</summary>
    public static void SumChecked<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, Stats.SumChecked<T, double>, allowEmpty: true);

    /// <summary>Writes the arithmetic mean of each vector.</summary>
    public static void Mean<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, Stats.Mean<T, double>, TensorColumns.Mean);

    /// <summary>Writes the sample variance of each vector, using divisor n - 1.</summary>
    public static void Variance<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, static lane => Stats.Variance<T, double>(lane),
                TensorColumns.Variance);

    /// <summary>Writes the population variance of each vector, using divisor n.</summary>
    public static void PopulationVariance<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, static lane => Stats.PopulationVariance<T, double>(lane),
                TensorColumns.PopulationVariance);

    /// <summary>Writes the sample standard deviation of each vector of at least two values.</summary>
    public static void StandardDeviation<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, Stats.StandardDeviation<T, double>,
                TensorColumns.StandardDeviation);

    /// <summary>Writes the population standard deviation of each nonempty vector.</summary>
    public static void PopulationStandardDeviation<T>(in ReadOnlyTensorSpan<T> matrix, int dimension,
        Span<double> destination) where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, Stats.PopulationStandardDeviation<T, double>,
                TensorColumns.PopulationStandardDeviation);

    /// <summary>Writes adjusted Fisher–Pearson skewness for each vector of at least three values.</summary>
    public static void Skewness<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> => Reduce(matrix, dimension, destination, Stats.Skewness<T, double>);

    /// <summary>Writes the population skewness of each nonempty vector.</summary>
    public static void PopulationSkewness<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, Stats.PopulationSkewness<T, double>);

    /// <summary>Writes the sample excess kurtosis of each vector of at least four values.</summary>
    public static void Kurtosis<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> => Reduce(matrix, dimension, destination, Stats.Kurtosis<T, double>);

    /// <summary>Writes the population excess kurtosis of each nonempty vector.</summary>
    public static void PopulationKurtosis<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, Stats.PopulationKurtosis<T, double>);

    private static void Reduce<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination,
        Func<ReadOnlySpan<T>, double> statistic, TensorColumns.Reduction? reduceColumns = null,
        bool allowEmpty = false) where T : struct
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)dimension, (uint)matrix.Rank, nameof(dimension));
        var length = checked((int)matrix.Lengths[dimension]);
        if (length == 0 && !allowEmpty)
        {
            throw new NumericsArgumentException("Expected nonempty vectors.", nameof(matrix));
        }

        // Check empty results first, before multiplying potentially large dimensions.
        if (matrix.IsEmpty && (matrix.Lengths[..dimension].Contains((nint)0)
            || matrix.Lengths[(dimension + 1)..].Contains((nint)0)))
        {
            return;
        }

        var count = 1;
        for (var i = 0; i < matrix.Rank; i++)
        {
            if (i != dimension)
            {
                count = checked(count * (int)matrix.Lengths[i]);
            }
        }

        if (destination.Length < count)
        {
            throw new NumericsArgumentException("The destination is too short.", nameof(destination));
        }

        destination = destination[..count];
        if (length == 0)
        {
            destination.Clear();
            return;
        }

        Span<nint> index = matrix.Rank <= 32 ? stackalloc nint[matrix.Rank] : new nint[matrix.Rank];
        GuardMatrix.EnsureNoOverlap(matrix, destination, index);
        index.Clear();
        if (dimension == matrix.Rank - 1 && matrix.IsDense && matrix.FlattenedLength <= int.MaxValue)
        {
            var values = matrix.GetSpan(index, (int)matrix.FlattenedLength);
            foreach (ref var result in destination)
            {
                result = statistic(values[..length]);
                values = values[length..];
            }

            return;
        }

        var hasColumns = reduceColumns is not null
            && TryReduceColumns(matrix, dimension, index, destination, reduceColumns);
        if (hasColumns && !destination.Contains(double.PositiveInfinity))
        {
            return;
        }

        // Keep the original element type, including for large integers. Reuse one buffer across
        // strided vectors so every pass of the span kernel sees the same logical input order.
        var scratch = length > 1 && matrix.Strides[dimension] != 1 ? ArrayPool<T>.Shared.Rent(length) : null;
        try
        {
            foreach (ref var result in destination)
            {
                if (!hasColumns || double.IsInfinity(result))
                {
                    result = statistic(TensorViews.ReadLane(matrix, index, dimension, scratch));
                }

                TensorViews.Advance(index, matrix.Lengths, dimension);
            }
        }
        finally
        {
            if (scratch is not null)
            {
                ArrayPool<T>.Shared.Return(scratch, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
            }
        }
    }

    /// <summary>
    /// Reduces vectors of doubles together if they start at neighboring elements, as the columns of a matrix do. A
    /// result that is infinite still needs its vector reduced alone. Returns <see langword="false"/>, and writes
    /// nothing, if the layout does not suit this.
    /// </summary>
    private static bool TryReduceColumns<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<nint> index,
        Span<double> destination, TensorColumns.Reduction reduce) where T : struct
    {
        // The results are in the order of the last dimension that stays.
        var last = dimension == matrix.Rank - 1 ? dimension - 1 : matrix.Rank - 1;

        if (typeof(T) != typeof(double) || !Vector.IsHardwareAccelerated || last < 0 || matrix.Strides[last] != 1
            || matrix.Lengths[last] < Vector<double>.Count
            || !TensorViews.TryGetStorageRange(
                matrix.Strides[dimension..], (int)matrix.Lengths[dimension], out var step, out var size)
            || step % CompetingStep == 0 || size > MaxColumnValues - (int)matrix.Lengths[last])
        {
            return false;
        }

        var columns = (int)matrix.Lengths[last];
        destination.Fill(double.PositiveInfinity);

        do
        {
            // SAFETY: the first vector starts at the current element. The others start at the elements after it, so the
            // range ends at the last element of the last vector.
            ReadOnlySpan<T> values;
            unsafe
            {
                values = MemoryMarshal.CreateReadOnlySpan(in matrix[index], size + columns - 1);
            }

            reduce(SpanViews.As<T, double>(values), step, destination[..columns]);
            destination = destination[columns..];
            index[last] = columns - 1;
        }
        while (TensorViews.Advance(index, matrix.Lengths, dimension));

        return true;
    }
}
