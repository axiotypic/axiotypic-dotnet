// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class KernelDensity
{
    /// <summary>Applies a rule to distinct values in ascending order, each with the number of times it counts.</summary>
    private static double ChooseBandwidth(
        ReadOnlySpan<double> values, ReadOnlySpan<double> weights, double total, BandwidthRule rule)
    {
        // Values that differ make at least two, whatever the weights. A smaller total means that they are shares.
        if (total < 2)
        {
            throw new NumericsArgumentException(
                $"The weights add up to {total}. A rule treats the total as the number of values, so it needs at least 2. " +
                "Multiply the weights by the size of the sample, or set the bandwidth.", nameof(weights));
        }

        // Fractions of the range cannot overflow when squared, and lose no digits if all the values are small.
        var range = values[^1] - values[0];
        var deviation = GetStandardDeviation(values, weights, total, range);
        return range * rule switch
        {
            BandwidthRule.NormalReference => Math.Pow(4.0 / 3.0, 0.2) * deviation * Math.Pow(total, -0.2),
            BandwidthRule.SheatherJones => ApplySheatherJones(
                values, weights, total, range, GetScale(values, weights, total, range, deviation, 1.349)),
            _ => 0.9 * GetScale(values, weights, total, range, deviation, 1.34) * Math.Pow(total, -0.2),
        };
    }

    /// <summary>Gets the smaller of two estimates of the spread, as a fraction of the range.</summary>
    /// <remarks>
    /// The divisor turns the interquartile range of a normal population into its standard deviation. If the interquartile
    /// range is zero, the spread is the standard deviation of the sample.
    /// </remarks>
    private static double GetScale(ReadOnlySpan<double> values, ReadOnlySpan<double> weights, double total, double range,
        double deviation, double divisor)
    {
        var quartiles = GetQuantile(values, weights, total, range, 0.75)
            - GetQuantile(values, weights, total, range, 0.25);
        return quartiles > 0 ? Math.Min(deviation, quartiles / divisor) : deviation;
    }

    /// <summary>Gets the sample standard deviation as a fraction of the range.</summary>
    private static double GetStandardDeviation(
        ReadOnlySpan<double> values, ReadOnlySpan<double> weights, double total, double range)
    {
        var mean = 0.0;
        for (var i = 0; i < values.Length; i++)
        {
            mean += weights[i] / total * ((values[i] - values[0]) / range);
        }

        var squares = 0.0;
        for (var i = 0; i < values.Length; i++)
        {
            var deviation = ((values[i] - values[0]) / range) - mean;
            squares += weights[i] * deviation * deviation;
        }

        return Math.Sqrt(squares / (total - 1));
    }

    /// <summary>Gets a quantile, as a fraction of the range above the smallest value.</summary>
    /// <remarks>
    /// This is the weighted form of <see cref="QuantileMethod.Linear"/> in Akinshin (2023), Weighted quantile estimators,
    /// https://arxiv.org/abs/2304.07265. Lay the values end to end, each as long as its weight. The quantile is their
    /// average over a stretch of length one. If every weight is one, that is the usual interpolation between two values.
    /// </remarks>
    private static double GetQuantile(
        ReadOnlySpan<double> values, ReadOnlySpan<double> weights, double total, double range, double probability)
    {
        var start = (total - 1) * probability;
        var (quantile, end, covered) = (0.0, 0.0, 0.0);
        for (var i = 0; i < values.Length && covered < 1; i++)
        {
            // Measure from the start of the stretch, because start + 1 can round. The parts then add up to exactly one,
            // so two quantiles inside the same value are equal.
            end += weights[i];
            var next = Math.Clamp(end - start, 0, 1);
            quantile += (next - covered) * ((values[i] - values[0]) / range);
            covered = next;
        }

        return quantile;
    }
}
