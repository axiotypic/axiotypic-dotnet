// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Numerics.ExactDouble;

namespace Axiotypic.Numerics;

/// <summary>Simple and exponentially weighted moving averages of one-dimensional samples.</summary>
/// <remarks>
/// Each method writes only its results. The destination may start at the same address as the input. See the
/// <see href="https://doi.org/10.18434/M32189">NIST/SEMATECH e-Handbook</see>, section 6.4.2.1 for the simple average
/// and section 6.3.2.4 for the exponential one, which it credits to
/// <see href="https://doi.org/10.1080/00401706.1959.10489860">Roberts (1959)</see>.
/// </remarks>
public static class MovingAverage
{
    /// <summary>Returns the arithmetic mean of each complete window of consecutive observations.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The window is outside 1 to the sample length.</exception>
    public static double[] Simple(ReadOnlySpan<double> values, int window)
    {
        var result = new double[WindowCount(values.Length, window)];
        Simple(values, window, result);
        return result;
    }

    /// <summary>Writes the arithmetic mean of each complete window of consecutive observations.</summary>
    /// <remarks>
    /// The result at index i covers indices i through i + window - 1. A NaN or opposing infinities
    /// make a window NaN. Other windows containing infinity have the sign of that infinity.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The window is outside 1 to the sample length.</exception>
    /// <exception cref="NumericsArgumentException">The destination is too short or overlaps at an offset.</exception>
    public static void Simple(ReadOnlySpan<double> values, int window, Span<double> destination)
    {
        var count = WindowCount(values.Length, window);
        Validate(values, destination, count);
        if (window == 1)
        {
            values.CopyTo(destination);
            return;
        }

        var start = 0;
        while (start < count)
        {
            // Rebuild after each block of windows to bound accumulated rounding error
            // without making the work quadratic. Read a departing value before writing
            // its slot so that computing the result in place is safe.
            var sum = new WindowSum();
            var end = Math.Min(count, start + window);
            for (var j = start; j < start + window; j++)
            {
                sum.Update(values[j], 1);
            }

            while (start < end)
            {
                var mean = sum.Mean(window);
                if (start + 1 < end)
                {
                    sum.Update(values[start], -1);
                    sum.Update(values[start + window], 1);
                }

                destination[start++] = mean;
            }
        }
    }

    /// <summary>Returns the recursive exponentially weighted average seeded with the first observation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Alpha must be positive and at most one.</exception>
    public static double[] Exponential(ReadOnlySpan<double> values, double alpha)
    {
        ValidateAlpha(alpha);
        var result = new double[values.Length];
        ExponentialCore(values, alpha, result);
        return result;
    }

    /// <summary>Writes one recursive exponentially weighted average per observation.</summary>
    /// <remarks>
    /// The first observation seeds the average. Each next value has weight alpha and the preceding
    /// average has weight 1 - alpha. At alpha = 1 the result is a copy. Otherwise NaN or an
    /// infinity stays in every later average, and infinities of both signs give NaN.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Alpha must be positive and at most one.</exception>
    /// <exception cref="NumericsArgumentException">The destination is too short or overlaps at an offset.</exception>
    public static void Exponential(ReadOnlySpan<double> values, double alpha, Span<double> destination)
    {
        ValidateAlpha(alpha);
        Validate(values, destination, values.Length);
        ExponentialCore(values, alpha, destination);
    }

    private static void ExponentialCore(ReadOnlySpan<double> values, double alpha, Span<double> destination)
    {
        if (alpha == 1 || values.IsEmpty)
        {
            values.CopyTo(destination);
            return;
        }

        var mean = values[0];
        destination[0] = mean;
        for (var i = 1; i < values.Length; i++)
        {
            var value = values[i];
            var difference = value - mean;
            // Opposite signs can cancel down to the rounding error in the difference. Use the same
            // correction as a quantile between these two values, including when the difference overflows.
            if (double.IsNegative(value) != double.IsNegative(mean) || !double.IsFinite(difference))
            {
                mean = Reduction.WeightedMean(mean, value, alpha);
            }
            else
            {
                mean = alpha <= 0.5
                    ? Math.FusedMultiplyAdd(alpha, difference, mean)
                    : Math.FusedMultiplyAdd(1 - alpha, -difference, value);
            }

            destination[i] = mean;
        }
    }

    private static int WindowCount(int length, int window)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(window, length);
        return length - window + 1;
    }

    private static void ValidateAlpha(double alpha)
    {
        if (alpha is not (> 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "Alpha must be positive and at most one.");
        }
    }

    private static void Validate(ReadOnlySpan<double> values, Span<double> destination, int count)
    {
        if (destination.Length < count || SpanViews.OverlapsAtOffset(values, destination[..count]))
        {
            throw new NumericsArgumentException("Supply space for every average, separately or in place.",
                nameof(destination));
        }
    }

    private struct WindowSum
    {
        private FiniteSum _sum;
        private int _missing;
        private int _positive;
        private int _negative;

        public void Update(double value, int direction)
        {
            if (double.IsFinite(value))
            {
                _sum.Add(direction * value);
            }
            else if (double.IsNaN(value))
            {
                _missing += direction;
            }
            else if (double.IsPositiveInfinity(value))
            {
                _positive += direction;
            }
            else
            {
                _negative += direction;
            }
        }

        public readonly double Mean(int window)
        {
            if (_missing > 0 || (_positive > 0 && _negative > 0))
            {
                return double.NaN;
            }

            if (_positive > 0 || _negative > 0)
            {
                return _positive > 0 ? double.PositiveInfinity : double.NegativeInfinity;
            }

            return _sum.Scale(1, window);
        }
    }
}
