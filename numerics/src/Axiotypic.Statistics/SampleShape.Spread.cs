// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class SampleShape
{
    // One over the 0.75 quantile of the standard normal distribution.
    private const double NormalScale = 1.4826022185056018;

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // One overload takes a span, one a tensor and one a series, and the attribute ranks the first two.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>
    /// Gets the median absolute deviation: the median of the distances of the values from their own median.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It measures spread as a standard deviation does, but a few extreme values hardly change it. By default the result
    /// is not scaled. For values from a normal distribution it is then about 0.674 of the standard deviation. Set
    /// <paramref name="matchNormal"/> to divide by that share, so that the result estimates the standard deviation of
    /// normal data.
    /// </para>
    /// <para>
    /// R's <c>mad</c> does scale by default, by 1.4826. The factor here is 1.4826022185056018, which has more digits.
    /// SciPy's <c>median_abs_deviation</c> does not scale by default.
    /// </para>
    /// <para>
    /// Each median of an even number of values is the mean of the middle two. The result is zero if more than half of the
    /// values are the same, and NaN if a value is missing or the median is not finite.
    /// </para>
    /// </remarks>
    /// <param name="sample">The values, in any order.</param>
    /// <param name="matchNormal">Whether to scale the result to match the standard deviation of normal data.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] sample = [1, 2, 3, 4, 100];
    /// double mad = SampleShape.MedianAbsoluteDeviation&lt;double&gt;(sample); // 1
    /// </code>
    /// The median is 3. The absolute deviations are 2, 1, 0, 1 and 97. Their median is 1.
    /// </example>
    public static double MedianAbsoluteDeviation<T>(ReadOnlySpan<T> sample, bool matchNormal = false)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(sample);
        using var buffer = new PooledBuffer<double>(sample.Length);
        var values = buffer.Values;

        if (!TryGetOffsets(sample, values))
        {
            return double.NaN;
        }

        var left = (values.Length - 1) / 2;
        var right = values.Length / 2;
        Selection.Place(values, left, right);
        var lower = values[left];
        var upper = values[right];
        if (!double.IsFinite(lower) || !double.IsFinite(upper))
        {
            return double.NaN;
        }

        // The midpoint can round to one of its neighbors. Measure to the nearer one and add half the gap
        // after selecting the middle distances. For an odd sample the gap is zero.
        foreach (ref var value in values)
        {
            value = value <= lower ? lower - value : value - upper;
        }

        Selection.Place(values, left, right);

        // Halve once to keep subnormal distances. If the sum overflows, the two halves can still fit.
        var combined = (upper - lower) + values[left];
        if (matchNormal && combined < DoubleConstants.SmallestNormal && values[right] < DoubleConstants.SmallestNormal)
        {
            // The sum of two subnormals is exact. Scaling after halving could lose half a step.
            return (combined + values[right]) * (0.5 * NormalScale);
        }

        var deviation = double.IsFinite(combined)
            ? Reduction.WeightedMean(combined, values[right], 0.5)
            : Reduction.WeightedMean(-lower, upper, 0.5) + Reduction.WeightedMean(values[left], values[right], 0.5);
        return deviation * (matchNormal ? NormalScale : 1.0);
    }

    /// <summary>Gets the median absolute deviation of a rank-one sample.</summary>
    /// <inheritdoc cref="MedianAbsoluteDeviation{T}(ReadOnlySpan{T}, bool)"/>
    [OverloadResolutionPriority(-1)]
    public static double MedianAbsoluteDeviation<T>(ReadOnlyTensorSpan<T> sample, bool matchNormal = false)
        where T : struct, INumberBase<T>
    {
        using var values = new TensorSample<T>(sample);
        return MedianAbsoluteDeviation(values.Values, matchNormal);
    }

    /// <inheritdoc cref="MedianAbsoluteDeviation{T}(ReadOnlySpan{T}, bool)"/>
    public static double MedianAbsoluteDeviation<T>(IReadOnlySeries<T> sample, bool matchNormal = false)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return MedianAbsoluteDeviation(sample.AsReadOnlySpan(), matchNormal);
    }

    /// <summary>
    /// Gets the interquartile range: the distance from the quantile at 0.25 to the quantile at 0.75, which the middle half
    /// of the values spans.
    /// </summary>
    /// <remarks>
    /// The default rule for the two quantiles, <see cref="QuantileMethod.Linear"/>, is also the default of <c>IQR</c> in R
    /// and <c>iqr</c> in SciPy. The rules can differ much for a small sample. The result is NaN if a value is missing, or
    /// if both quantiles are the same infinity.
    /// </remarks>
    /// <param name="sample">The values, in any order.</param>
    /// <param name="method">How to estimate the two quantiles.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="method"/> is not a named method.</exception>
    public static double InterquartileRange<T>(
        ReadOnlySpan<T> sample, QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(sample);
        Stats.ValidateQuantileMethod(method);
        using var buffer = new PooledBuffer<double>(sample.Length);
        return TryGetOffsets(sample, buffer.Values)
            ? Stats.InterquartileRange(buffer.Values, method)
            : double.NaN;
    }

    /// <summary>Gets the interquartile range of a rank-one sample.</summary>
    /// <inheritdoc cref="InterquartileRange{T}(ReadOnlySpan{T}, QuantileMethod)"/>
    [OverloadResolutionPriority(-1)]
    public static double InterquartileRange<T>(
        ReadOnlyTensorSpan<T> sample, QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
    {
        Stats.ValidateQuantileMethod(method);
        using var values = new TensorSample<T>(sample);
        return InterquartileRange(values.Values, method);
    }

    /// <inheritdoc cref="InterquartileRange{T}(ReadOnlySpan{T}, QuantileMethod)"/>
    public static double InterquartileRange<T>(
        IReadOnlySeries<T> sample, QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return InterquartileRange(sample.AsReadOnlySpan(), method);
    }

#pragma warning restore RS0026

    private static bool TryGetOffsets<T>(ReadOnlySpan<T> sample, Span<double> values)
        where T : struct, INumberBase<T>
    {
        if (!Stats.TryConvert(sample, values, out _))
        {
            return false;
        }

        if (NumericsNumberHelper.ConvertsExactlyToDouble<T>())
        {
            return true;
        }

        // An extreme value can be far from the middle even when the middle values all round to the same
        // double. Find a sample value near the median, then subtract it before converting those close values.
        var middle = values.Length / 2;
        Selection.Place(values, middle, middle);
        var origin = T.Zero;
        foreach (var value in sample)
        {
            if (NumericsNumberHelper.ConvertInputChecked<T, double>(value) == values[middle])
            {
                origin = value;
                break;
            }
        }

        if (!T.IsZero(origin) && T.IsFinite(origin))
        {
            for (var i = 0; i < sample.Length; i++)
            {
                values[i] = Distances.Difference(sample[i], origin);
                if (!double.IsFinite(values[i]) && T.IsFinite(sample[i]))
                {
                    // A difference of opposite signs can overflow even if both values fit.
                    return Stats.TryConvert(sample, values, out _);
                }
            }
        }

        return true;
    }
}
