// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>A closed interval and the fraction of the sample it contains.</summary>
/// <param name="Lower">The inclusive lower endpoint.</param>
/// <param name="Upper">The inclusive upper endpoint.</param>
/// <param name="CoveredMass">The probability of all draws between the endpoints, including ties.</param>
public readonly record struct CredibleInterval(double Lower, double Upper, double CoveredMass);

public sealed partial class VariableDraws
{
    /// <summary>Finds the shortest contiguous interval for one element across all chains.</summary>
    /// <remarks>
    /// The interval contains at least the requested fraction <paramref name="level"/> of the sorted draws.
    /// After reweighting, use the sum of the normalized weights and ignore draws of zero weight. Endpoints are observed
    /// values without interpolation. Equal widths favor the lowest lower endpoint. All ties at either endpoint count,
    /// so <see cref="CredibleInterval.CoveredMass"/> can exceed the requested level.
    /// A single interval can span a gap between modes. A nonlinear transformation can change which window is shortest.
    /// For a central interval, use <see cref="Summary(int, double)"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The level is outside (0, 1) or the element is out of range.
    /// </exception>
    public CredibleInterval ShortestInterval(double level = 0.9, int element = 0)
    {
        if (level is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }

        var values = Draws(element);
        var count = values.Length;
        double[]? weights = null;
        if (_weights is not null)
        {
            // Excluded predictions can have no value. Keep only the support and sort private copies.
            weights = new double[count];
            count = 0;
            for (var i = 0; i < values.Length; i++)
            {
                if (_weights[i] > 0)
                {
                    values[count] = values[i];
                    weights[count++] = _weights[i];
                }
            }
        }

        Array.Sort(values, weights, 0, count);
        return ShortestWindow(values.AsSpan(0, count), weights, level);
    }

    private static CredibleInterval ShortestWindow(ReadOnlySpan<double> values, double[]? weights, double level)
    {
        // The entire support has mass one even when the normalized weights round down.
        var best = new CredibleInterval(values[0], values[^1], 1);
        var mass = new CompensatedSum();
        var left = 0;
        for (var right = 0; right < values.Length; right++)
        {
            if (weights is not null)
            {
                mass.Add(weights[right]);
            }

            // Move each endpoint past a whole group of ties so the mass is that of the closed interval.
            if (right + 1 < values.Length && values[right + 1] == values[right])
            {
                continue;
            }

            // Once a left endpoint qualifies, extending its window can only make it wider.
            while (left <= right)
            {
                var covered = weights is null ? (double)(right - left + 1) / values.Length : Math.Min(1, mass.Value);
                if (covered < level)
                {
                    break;
                }

                var lower = values[left];
                if (IsShorter(lower, values[right], best.Lower, best.Upper))
                {
                    best = new CredibleInterval(lower, values[right], covered);
                }

                do
                {
                    if (weights is not null)
                    {
                        mass.Add(-weights[left]);
                    }

                    left++;
                }
                while (left <= right && values[left] == lower);
            }
        }

        return best;
    }

    private static bool IsShorter(double lower, double upper, double bestLower, double bestUpper)
    {
        var width = upper - lower;
        var previous = bestUpper - bestLower;
        if (width == previous && double.IsInfinity(width))
        {
            // Both differences overflow. At this scale halving all four endpoints is exact.
            return IsShorter(lower / 2, upper / 2, bestLower / 2, bestUpper / 2);
        }

        // Distinct widths can round to the same double. A true tie keeps the earlier window.
        return width != previous ? width < previous :
            FloatingPointSummation<double>.RoundingError(upper, -lower, width) <
            FloatingPointSummation<double>.RoundingError(bestUpper, -bestLower, previous);
    }
}
