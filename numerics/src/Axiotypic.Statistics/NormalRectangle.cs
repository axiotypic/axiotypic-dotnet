// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Integration;

namespace Axiotypic.Statistics;

/// <summary>
/// The probability that two standard normal variables with a correlation both fall in their own range. A limit can be
/// infinite.
/// </summary>
/// <remarks>
/// The common formulas subtract probabilities of larger areas, so they lose all the digits of a small result. This adds
/// positive terms, and its result keeps its digits however small it is.
/// </remarks>
internal readonly record struct NormalRectangle(double LowX, double HighX, double LowY, double HighY)
{
    // Beyond this many standard deviations, less than a rounding error is left of a normal distribution.
    private const double Reach = 8.5;

    // A step of the integration can change the integrand by a factor of up to about e to this power. The rule below
    // integrates such an exponential to the last digits.
    private const double StepLimit = 20.0;

    private static readonly GaussLegendreRule s_rule = GaussLegendreRule.Create(20);

    /// <summary>
    /// Gets the slope of the logarithm of the probability at a point <paramref name="z"/> that is not negative, where
    /// the correlation is the hyperbolic tangent of it.
    /// </summary>
    public double GetSlopeOfLogProbability(double z)
    {
        var link = new Link(z);
        var (probability, exponent, slope, size) = Integrate(link);

        // The derivative of the probability by the correlation is also the density at two corners less that at the
        // others.
        var rising = GetDensity(link, LowX, LowY, exponent) + GetDensity(link, HighX, HighY, exponent);
        var falling = GetDensity(link, LowX, HighY, exponent) + GetDensity(link, HighX, LowY, exponent);
        var scale = link.Spread / (Math.Tau * probability);

        // Both forms add terms of both signs. In a narrow rectangle the corners nearly cancel, and in a wide one the
        // integral can. The form with the smaller terms loses fewer digits.
        return (rising + falling) * scale <= size ? (rising - falling) * scale : slope;
    }

    /// <summary>
    /// Gets the probability at a correlation of <c>tanh(z)</c>, for a <paramref name="z"/> that is not negative.
    /// </summary>
    /// <returns>A value and the power of e to multiply it by, because the product can be too small for a
    /// <see cref="double"/>.</returns>
    public (double Value, double Exponent) GetProbability(double z)
    {
        var (value, exponent, _, _) = Integrate(new Link(z));
        return (value, exponent);
    }

    /// <summary>
    /// Integrates over x the density of x times the probability of the range of y for that x.
    /// </summary>
    /// <returns>The probability and its power of e, the slope of its logarithm, and the size of the terms that the slope
    /// adds up. The size is infinite if the slope leaves out a part.</returns>
    private (double Value, double Exponent, double Slope, double Size) Integrate(Link link)
    {
        var start = GetDensestX(link);

        // Between these two, y is almost certain to be in its range, and the integral has a closed form.
        var certainLow = Math.Max(LowX, (LowY + (Reach * link.Spread)) / link.Correlation);
        var certainHigh = Math.Min(HighX, (HighY - (Reach * link.Spread)) / link.Correlation);

        // A range far from the densest point holds next to nothing of the integral.
        if (certainLow < certainHigh && certainLow - start < 1.0 && start - certainHigh < 1.0)
        {
            var middle = NormalRange.Create(certainLow, certainHigh, certainHigh - certainLow);
            var sum = middle.Value + Integrate(link, certainLow, LowX, middle.Exponent).Value
                + Integrate(link, certainHigh, HighX, middle.Exponent).Value;
            return (sum, middle.Exponent, double.NaN, double.PositiveInfinity);
        }

        var exponent = (-0.5 * start * start) + GetRangeOfY(link, start).Exponent;
        var below = Integrate(link, start, LowX, exponent);
        var above = Integrate(link, start, HighX, exponent);
        var value = below.Value + above.Value;
        return (value, exponent, (below.Slope + above.Slope) / value, (below.Size + above.Size) / value);
    }

    /// <summary>
    /// Integrates from <paramref name="start"/> outward, where the integrand falls in the end, and divides by a power
    /// of e. The slope and the size are integrals too, so they still need dividing by the probability.
    /// </summary>
    private (double Value, double Slope, double Size) Integrate(Link link, double start, double end, double exponent)
    {
        var (sum, slope, size) = (0.0, 0.0, 0.0);
        var sign = end < start ? -1.0 : 1.0;

        while (start != end)
        {
            // The second derivative of the logarithm of the integrand is from -1 / s² to 0, where s is the spread. With
            // the first derivative here, that limits how much it can change in a step.
            var change = link.Spread
                * Math.Abs((link.Correlation / link.Spread * GetRangeOfY(link, start).Mean) - start);
            var step = link.Spread * 2.0 * StepLimit / (change + Math.Sqrt((change * change) + (2.0 * StepLimit)));
            var next = start + (sign * step);

            // The step can also be too small to change the start. If the range has no end, the start is then so far out
            // that nothing is left to add.
            if (next == start && double.IsInfinity(end))
            {
                break;
            }

            if (Math.Abs(end - start) <= step || next == start)
            {
                next = end;
            }

            var half = 0.5 * Math.Abs(next - start);
            var part = 0.0;

            for (var i = 0; i < s_rule.Nodes.Length; i++)
            {
                var x = start + (sign * half * (1.0 + s_rule.Nodes[i]));
                var range = GetRangeOfY(link, x);
                var weight = half / NormalFunctions.SqrtTwoPi * s_rule.Weights[i] * range.Value
                    * Math.Exp((-0.5 * x * x) + range.Exponent - exponent);

                // The derivative of the logarithm of the probability of y for this x. At a correlation of zero it is the
                // product of x and the mean of y.
                var first = link.Spread * x * range.Mean;
                var second = link.Correlation * range.Shortfall;
                part += weight;
                slope += weight * (first + second);
                size += weight * (Math.Abs(first) + Math.Abs(second));
            }

            sum += part;
            start = next;

            // This also stops at a NaN.
            if (!(part > 1e-17 * sum))
            {
                break;
            }
        }

        return (sum, slope, size);
    }

    /// <summary>Gets the x of the point in the rectangle where the density is highest.</summary>
    private double GetDensestX(Link link)
    {
        if (LowX <= 0.0 && HighX >= 0.0 && LowY <= 0.0 && HighY >= 0.0)
        {
            return 0.0;
        }

        var (best, smallest) = (0.0, double.PositiveInfinity);

        foreach (var x in (ReadOnlySpan<double>)[LowX, HighX])
        {
            Compare(x, x, Math.Clamp(link.Correlation * x, LowY, HighY));
        }

        foreach (var y in (ReadOnlySpan<double>)[LowY, HighY])
        {
            var x = Math.Clamp(link.Correlation * y, LowX, HighX);
            Compare(x, y, x);
        }

        return best;

        void Compare(double x, double given, double other)
        {
            if (double.IsFinite(given))
            {
                var distance = link.Standardize(other, given);
                var size = (given * given) + (distance * distance);

                if (size < smallest)
                {
                    (best, smallest) = (x, size);
                }
            }
        }
    }

    private NormalRange GetRangeOfY(Link link, double x)
    {
        // Rounding can give both limits of a narrow range the same distance from x, so take the width from the limits.
        return NormalRange.Create(
            link.Standardize(LowY, x), link.Standardize(HighY, x), (HighY - LowY) / link.Spread);
    }

    // Leaves out the factor 1 / (2πs), where s is the spread.
    private static double GetDensity(Link link, double x, double y, double exponent)
    {
        if (double.IsInfinity(x) || double.IsInfinity(y))
        {
            return 0.0;
        }

        var distance = link.Standardize(y, x);
        return Math.Exp((-0.5 * x * x) - (0.5 * distance * distance) - exponent);
    }

    /// <summary>A correlation, from 0 to 1, that also keeps its digits when it is close to 1.</summary>
    private readonly struct Link(double z)
    {
        // One less the correlation.
        private readonly double _gap = 2.0 / (Math.Exp(2.0 * z) + 1.0);

        public double Correlation { get; } = Math.Tanh(z);

        /// <summary>Gets the standard deviation of one variable when the other is known.</summary>
        public double Spread { get; } = 1.0 / Math.Cosh(z);

        /// <summary>
        /// Gets how far <paramref name="value"/> lies from its mean when the other variable is <paramref
        /// name="given"/>, in standard deviations.
        /// </summary>
        public double Standardize(double value, double given)
        {
            // The first form keeps the digits of a small value, and the second those of the gap.
            var distance = Correlation < 0.5
                ? Math.FusedMultiplyAdd(-Correlation, given, value)
                : value - given + (_gap * given);
            return distance / Spread;
        }
    }

    /// <summary>
    /// The probability of a range of a standard normal variable, as a value and the power of e to multiply it by, the
    /// mean of the variable in that range, and how far the mean of its square falls short of 1.
    /// </summary>
    private readonly record struct NormalRange(double Value, double Exponent, double Mean, double Shortfall)
    {
        private static readonly GaussLegendreRule s_narrowRule = GaussLegendreRule.Create(8);

        public static NormalRange Create(double low, double high, double width)
        {
            var middle = low + (0.5 * width);

            if (width * (1.0 + Math.Abs(middle)) < 1.0)
            {
                return CreateNarrow(middle, width);
            }

            if (low < 0.0 && high <= 0.0)
            {
                var opposite = Create(-high, -low, width);
                return opposite with { Mean = -opposite.Mean };
            }

            if (low < 0.0)
            {
                var value = 1.0 - NormalFunctions.Tail(-low) - NormalFunctions.Tail(high);
                var (lowDensity, highDensity) = (Math.Exp(-0.5 * low * low), Math.Exp(-0.5 * high * high));
                var scale = 1.0 / (NormalFunctions.SqrtTwoPi * value);
                return new NormalRange(
                    value,
                    0.0,
                    (lowDensity - highDensity) * scale,
                    (Multiply(high, highDensity) - Multiply(low, lowDensity)) * scale);
            }
            else
            {
                var fall = double.IsPositiveInfinity(high) ? 0.0 : Math.Exp(-width * middle);
                var value = NormalFunctions.ScaledTail(low)
                    - (fall == 0.0 ? 0.0 : fall * NormalFunctions.ScaledTail(high));
                var scale = 1.0 / (NormalFunctions.SqrtTwoPi * value);
                return new NormalRange(
                    value, -0.5 * low * low, (1.0 - fall) * scale, (Multiply(high, fall) - low) * scale);
            }

            // An infinite limit has a density of zero, and so does the product.
            static double Multiply(double limit, double density)
            {
                return density == 0.0 ? 0.0 : limit * density;
            }
        }

        /// <summary>
        /// Adds up the density in a range where it changes little. The difference of two probabilities would lose digits
        /// there.
        /// </summary>
        private static NormalRange CreateNarrow(double middle, double width)
        {
            var (sum, first, second) = (0.0, 0.0, 0.0);

            for (var i = 0; i < s_narrowRule.Nodes.Length; i++)
            {
                var offset = 0.5 * width * s_narrowRule.Nodes[i];
                var weight = s_narrowRule.Weights[i] * Math.Exp(-offset * (middle + (0.5 * offset)));
                sum += weight;
                first += weight * offset;
                second += weight * offset * offset;
            }

            var mean = first / sum;
            return new NormalRange(
                0.5 * width * sum / NormalFunctions.SqrtTwoPi,
                -0.5 * middle * middle,
                middle + mean,
                1.0 - (middle * middle) - (2.0 * middle * mean) - (second / sum));
        }
    }
}
