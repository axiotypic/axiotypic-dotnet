// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>Distances between real-valued vectors and between rows of matrices.</summary>
/// <remarks>
/// Results are computed in double precision. Missing values propagate to the affected pairs.
/// Cosine distance is undefined for a zero vector and correlation distance for a constant vector.
/// Both return NaN in those cases.
/// </remarks>
public static partial class Distances
{
    /// <summary>Computes a distance between nonempty vectors of the same length.</summary>
    /// <exception cref="EmptySequenceException">The first vector is empty.</exception>
    /// <exception cref="NumericsArgumentException">The vectors have different lengths.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The metric is not a named one.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// int[] a = [0, 0];
    /// int[] b = [3, 4];
    /// double straight = Distances.Between(a, b);                          // 5
    /// double alongAxes = Distances.Between(a, b, DistanceMetric.Manhattan); // 7
    /// </code>
    /// </example>
    public static double Between<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y,
        DistanceMetric metric = DistanceMetric.Euclidean)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(x);
        if (x.Length != y.Length)
        {
            throw new NumericsArgumentException("The vectors must have the same length.", nameof(y));
        }

        ValidateMetric(metric);
        return Compute(x, y, metric);
    }

    internal static void ValidateMetric(DistanceMetric metric)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)metric, (uint)DistanceMetric.Correlation, nameof(metric));
    }

    // Inlined so that a pair of narrow rows costs one call.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Compute<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, DistanceMetric metric)
        where T : struct, INumberBase<T>
    {
        if (metric == DistanceMetric.Correlation)
        {
            return x.Length == 1 ? double.NaN : 1 - Stats.PearsonCorrelation<T, T, double>(x, y);
        }

        if (metric == DistanceMetric.Cosine)
        {
            return CosineDistance(x, y);
        }

        if (metric == DistanceMetric.Manhattan)
        {
            return Accumulate<T, AbsoluteSum>(x, y);
        }

        if (metric == DistanceMetric.Chebyshev)
        {
            return Accumulate<T, AbsoluteMaximum>(x, y);
        }

        var result = Accumulate<T, SquareSum>(x, y);
        if (NeedsScaling(result))
        {
            return ScaledNorm(x, y, metric);
        }

        return metric == DistanceMetric.Euclidean ? Math.Sqrt(result) : result;
    }

    // The norm can be representable even when its square overflows or underflows.
    private static bool NeedsScaling(double squares) =>
        squares <= DenseMatrix.SmallProductSum || double.IsPositiveInfinity(squares);

    internal static double Difference<T>(T x, T y)
        where T : struct, INumberBase<T>
    {
        // Preserve unit differences near the integer limits and avoid unsigned underflow.
        if (!NumericsNumberHelper.ConvertsExactlyToDouble<T>() && T.IsNegative(x) == T.IsNegative(y)
            && !T.IsNaN(x) && !T.IsNaN(y))
        {
            return NumericsNumberHelper.SubtractSameSign(x, y);
        }

        return NumericsNumberHelper.ConvertInputChecked<T, double>(x)
            - NumericsNumberHelper.ConvertInputChecked<T, double>(y);
    }

    private static double ScaledNorm<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, DistanceMetric metric)
        where T : struct, INumberBase<T>
    {
        double scale = 0;
        for (var i = 0; i < x.Length; i++)
        {
            scale = Math.Max(scale, Math.Abs(Difference(x[i], y[i])));
        }

        if (scale == 0 || !double.IsFinite(scale))
        {
            return scale;
        }

        double sum = 0;
        for (var i = 0; i < x.Length; i++)
        {
            var ratio = Difference(x[i], y[i]) / scale;
            sum += ratio * ratio;
        }

        return metric == DistanceMetric.Euclidean ? scale * Math.Sqrt(sum) : (sum * scale) * scale;
    }

    private static double CosineDistance<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y)
        where T : struct, INumberBase<T>
    {
        var scaledX = new SampleCenter<T, double>(x, aboutZero: true);
        var scaledY = new SampleCenter<T, double>(y, aboutZero: true);
        double xx = 0, yy = 0, xy = 0;
        for (var i = 0; i < x.Length; i++)
        {
            var a = scaledX.GetValue(x[i]);
            var b = scaledY.GetValue(y[i]);
            xx += a * a;
            yy += b * b;
            xy += a * b;
        }

        return FinishAngle(xy, xx, yy);
    }

    private static double FinishAngle(double dot, double squareX, double squareY) =>
        1 - Math.Clamp(dot / Math.Sqrt(squareX * squareY), -1, 1);
}
