// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>The Shapiro–Wilk test of whether a sample comes from a normal population.</summary>
/// <remarks>
/// The test compares the sorted sample with the pattern expected from a normal distribution. A low W indicates a
/// departure from that pattern. The p-value accounts for sample size. A large p-value leaves normality plausible,
/// but a small sample can hide substantial departures.
/// </remarks>
public static class ShapiroWilkTest
{
    /// <summary>Tests a sample of at least three independent observations for normality.</summary>
    /// <remarks>
    /// <para>A small p-value is evidence against normality. The probability is exact for three observations and
    /// approximate for larger samples. Above 5,000 observations it can be unreliable. A constant sample, a missing
    /// value or an infinity gives NaN for both results. Sorting uses a pooled copy in double precision.</para>
    /// <para>See <see href="https://doi.org/10.1093/biomet/52.3-4.591">Shapiro and Wilk (1965)</see> for the test, and
    /// <see href="https://doi.org/10.2307/2986146">Royston (1995)</see> for the approximation, algorithm AS R94.</para>
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sample contains fewer than three observations.</exception>
    public static ShapiroWilkTestResult Normality<T>(ReadOnlySpan<T> sample)
        where T : struct, INumberBase<T>
    {
        var n = sample.Length;
        if (n < 3)
        {
            NumericsArgumentException.Throw("The Shapiro–Wilk test needs at least three observations.");
        }

        var center = new SampleCenter<T, double>(sample);
        if (center.IsConstant || !double.IsFinite(center.MeanOffset))
        {
            return new ShapiroWilkTestResult { Statistic = double.NaN, PValue = double.NaN };
        }

        if (n == 3)
        {
            return ThreeValues(sample, center);
        }

        using var buffer = new PooledBuffer<double>(n);
        var sorted = buffer.Values;
        for (var i = 0; i < n; i++)
        {
            sorted[i] = center.GetValue(sample[i]);
        }

        sorted.Sort();
        var statistic = GetStatistic(sorted, center.MeanOffset);
        return new ShapiroWilkTestResult { Statistic = statistic, PValue = GetProbability(statistic, n) };
    }

    /// <summary>Tests a rank-one sample for normality.</summary>
    /// <inheritdoc cref="Normality{T}(ReadOnlySpan{T})"/>
    [OverloadResolutionPriority(-1)]
    public static ShapiroWilkTestResult Normality<T>(ReadOnlyTensorSpan<T> sample)
        where T : struct, INumberBase<T>
    {
        using var values = new TensorSample<T>(sample);
        return Normality(values.Values);
    }

    /// <inheritdoc cref="Normality{T}(ReadOnlySpan{T})"/>
    public static ShapiroWilkTestResult Normality<T>(IReadOnlySeries<T> sample)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Normality(sample.AsReadOnlySpan());
    }

    private static ShapiroWilkTestResult ThreeValues<T>(ReadOnlySpan<T> sample, SampleCenter<T, double> center)
        where T : struct, INumberBase<T>
    {
        // The two shortest of the three distances are the gaps between adjacent observations.
        Span<double> gaps = [Gap(sample[0], sample[1]), Gap(sample[1], sample[2]), Gap(sample[2], sample[0])];
        gaps.Sort();

        // For three observations W = cos²(angle), where the angle lies between zero and π/6.
        // Compute the complementary angle from the gaps to retain a small probability near a tie.
        var ratio = gaps[0] / gaps[1];
        var tangent = (1.0 - ratio) / (Math.Sqrt(3.0) * (1.0 + ratio));
        return new ShapiroWilkTestResult
        {
            Statistic = Math.Max(0.75, 1.0 / (1.0 + (tangent * tangent))),
            PValue = Math.Min(1.0, 6.0 / Math.PI * Math.Atan(Math.Sqrt(3.0) * ratio / (2.0 + ratio))),
        };

        double Gap(T a, T b)
        {
            if (center.IsBelowResult)
            {
                return Math.Abs(center.GetSmallDistance(a, b));
            }

            // A distant third value can leave two large neighbors indistinguishable in double precision.
            // Subtract them first when the signs agree. With opposite signs, scale first to avoid overflow.
            return !NumericsNumberHelper.ConvertsExactlyToDouble<T>() && T.IsNegative(a) == T.IsNegative(b)
                ? Math.ScaleB(Math.Abs(NumericsNumberHelper.SubtractSameSign(a, b)), -center.Exponent)
                : Math.Abs(center.GetValue(a) - center.GetValue(b));
        }
    }

    // Royston (1992), Approximating the Shapiro-Wilk W-test for non-normality, and AS R94 (1995).
    // The weights have unit norm and opposite signs at opposite ends. Form the weighted sum in pairs.
    private static double GetStatistic(ReadOnlySpan<double> sorted, double mean)
    {
        var n = sorted.Length;
        using var buffer = new PooledBuffer<double>(n / 2);
        var weights = buffer.Values;
        GetWeights(n, weights);
        var projection = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < weights.Length; i++)
        {
            projection.Add(weights[i] * (sorted[n - 1 - i] - sorted[i]));
        }

        var squares = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        foreach (var value in sorted)
        {
            var deviation = value - mean;
            squares.Add(deviation * deviation);
        }

        var sum = projection.GetSum();
        return Math.Min(1.0, sum * sum / squares.GetSum());
    }

    private static void GetWeights(int n, Span<double> weights)
    {
        // Start with the upper half of the expected normal order statistics, using Blom's plotting positions.
        var squares = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < weights.Length; i++)
        {
            var score = NormalFunctions.UpperQuantile((i + 0.625) / (n + 0.25));
            weights[i] = score;
            squares.Add(score * score);
        }

        // Correct the outermost pair (two pairs from n = 6) and give the other scores the remaining norm.
        var norm = Math.Sqrt(2.0 * squares.GetSum());
        var u = 1.0 / Math.Sqrt(n);
        var first = weights[0] / norm
            + u * (0.221157 + u * (-0.147981 + u * (-2.07119 + u * (4.434685 - u * 2.706056))));
        var remaining = squares.GetSum() - (weights[0] * weights[0]);
        var target = 0.5 - (first * first);
        weights[0] = first;
        if (n > 5)
        {
            var second = weights[1] / norm
                + u * (0.042981 + u * (-0.293762 + u * (-1.752461 + u * (5.682633 - u * 3.582633))));
            remaining -= weights[1] * weights[1];
            target -= second * second;
            weights[1] = second;
        }

        var scale = Math.Sqrt(target / remaining);
        for (var i = n > 5 ? 2 : 1; i < weights.Length; i++)
        {
            weights[i] *= scale;
        }
    }

    private static double GetProbability(double statistic, int n)
    {
        var transformed = Math.Log(1.0 - statistic);
        double mean;
        double logDeviation;
        if (n <= 11)
        {
            var distance = (-2.273 + (0.459 * n)) - transformed;
            if (distance <= 0.0)
            {
                return 0.0;
            }

            transformed = -Math.Log(distance);
            mean = 0.5440 + n * (-0.39978 + n * (0.025054 - n * 0.0006714));
            logDeviation = 1.3822 + n * (-0.77857 + n * (0.062767 - n * 0.0020322));
        }
        else
        {
            var log = Math.Log(n);
            mean = -1.5861 + log * (-0.31082 + log * (-0.083751 + log * 0.0038915));
            logDeviation = -0.4803 + log * (-0.082676 + log * 0.0030302);
        }

        return NormalDistribution.Standard.UpperProbability((transformed - mean) / Math.Exp(logDeviation));
    }
}
