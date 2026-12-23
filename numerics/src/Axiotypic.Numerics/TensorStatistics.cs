// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>Reduces one dimension of a tensor of any positive rank.</summary>
/// <remarks>
/// The destination holds one double per vector in row-major order of the remaining dimensions.
/// For a matrix, dimension zero reduces each column and one each row. A vector gives one result.
/// The written part of the destination must not overlap any input element. Extra space is untouched.
/// An invalid dimension throws <see cref="ArgumentOutOfRangeException"/>. A vector that is too short, a short
/// destination and an overlap throw <see cref="NumericsArgumentException"/>. A vector length or a number of results
/// above <see cref="int.MaxValue"/> throws <see cref="OverflowException"/>.
/// </remarks>
public static class TensorStatistics
{
    /// <summary>Writes each vector's sum in double precision. Empty vectors sum to zero.</summary>
    public static void SumChecked<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, SpanPrimitives.SumChecked<T, double>, allowEmpty: true);

    /// <summary>Writes the arithmetic mean of each vector.</summary>
    public static void Mean<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> => Reduce(matrix, dimension, destination, SpanPrimitives.Mean<T, double>);

    /// <summary>Writes the sample variance of each vector, using divisor n - 1.</summary>
    public static void Variance<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, static lane => SpanPrimitives.Variance<T, double>(lane));

    /// <summary>Writes the population variance of each vector, using divisor n.</summary>
    public static void PopulationVariance<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, static lane => SpanPrimitives.PopulationVariance<T, double>(lane));

    /// <summary>Writes the sample standard deviation of each vector of at least two values.</summary>
    public static void StandardDeviation<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, SpanPrimitives.StandardDeviation<T, double>);

    /// <summary>Writes the population standard deviation of each nonempty vector.</summary>
    public static void PopulationStandardDeviation<T>(in ReadOnlyTensorSpan<T> matrix, int dimension,
        Span<double> destination) where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, SpanPrimitives.PopulationStandardDeviation<T, double>);

    /// <summary>Writes adjusted Fisher–Pearson skewness for each vector of at least three values.</summary>
    public static void Skewness<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> => Reduce(matrix, dimension, destination, SpanPrimitives.Skewness<T, double>);

    /// <summary>Writes the population skewness of each nonempty vector.</summary>
    public static void PopulationSkewness<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, SpanPrimitives.PopulationSkewness<T, double>);

    /// <summary>Writes the sample excess kurtosis of each vector of at least four values.</summary>
    public static void Kurtosis<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> => Reduce(matrix, dimension, destination, SpanPrimitives.Kurtosis<T, double>);

    /// <summary>Writes the population excess kurtosis of each nonempty vector.</summary>
    public static void PopulationKurtosis<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination)
        where T : struct, INumberBase<T> =>
            Reduce(matrix, dimension, destination, SpanPrimitives.PopulationKurtosis<T, double>);

    private static void Reduce<T>(in ReadOnlyTensorSpan<T> matrix, int dimension, Span<double> destination,
        Func<ReadOnlySpan<T>, double> statistic, bool allowEmpty = false) where T : struct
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

        // Keep the original element type, including for large integers. Reuse one buffer across
        // strided vectors so every pass of the span kernel sees the same logical input order.
        var scratch = length > 1 && matrix.Strides[dimension] != 1 ? ArrayPool<T>.Shared.Rent(length) : null;
        try
        {
            foreach (ref var result in destination)
            {
                result = statistic(TensorViews.ReadLane(matrix, index, dimension, scratch));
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
}
