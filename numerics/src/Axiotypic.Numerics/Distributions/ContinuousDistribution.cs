// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// A continuous probability distribution. Each instance is immutable, so it can be reused and shared between threads.
/// </summary>
/// <remarks>
/// Each tail is calculated directly, so a small probability keeps its precision. Use <see cref="UpperProbability"/>
/// and not 1 - <see cref="CumulativeProbability"/>, which loses it. A NaN argument or probability gives NaN.
/// </remarks>
public abstract class ContinuousDistribution
{
    private protected ContinuousDistribution()
    {
    }

    /// <summary>Gets the mean, or NaN if the distribution has none.</summary>
    public abstract double Mean { get; }

    /// <summary>
    /// Gets the variance, which is infinite for some distributions with a mean and NaN for one without.
    /// </summary>
    public abstract double Variance { get; }

    /// <summary>Gets the square root of the variance.</summary>
    public virtual double StandardDeviation => Math.Sqrt(Variance);

    /// <summary>Draws one value by applying the quantile function to an open-interval uniform draw.</summary>
    /// <remarks>
    /// The source belongs to the caller. Reusing it continues the stream across distributions.
    /// A value can be zero or infinite where <see cref="Quantile"/> says so.
    /// </remarks>
    public double Sample(IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        return Quantile(rng.NextOpenDouble());
    }

    /// <summary>Draws the same values as <paramref name="count"/> calls to <see cref="Sample(IRandomSource)"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
    public double[] Sample(int count, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var values = new double[count];
        Sample(values, rng);
        return values;
    }

    /// <summary>Fills a span with the same values as repeated calls to <see cref="Sample(IRandomSource)"/>.</summary>
    public void Sample(Span<double> destination, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        // A source that the caller wrote can throw. The values drawn before that must be in the destination.
        if (rng is Pcg64Dxsm or Philox && destination.Length >= VectorKernels.MinimumLength
            && TrySampleMany(destination, rng))
        {
            return;
        }

        foreach (ref var value in destination)
        {
            value = Sample(rng);
        }
    }

    /// <summary>
    /// Fills a tensor in row-major order with the same values as repeated calls to <see cref="Sample(IRandomSource)"/>.
    /// </summary>
    /// <exception cref="NumericsArgumentException">Multiple elements share a destination.</exception>
    [OverloadResolutionPriority(-1)]
    public void Sample(TensorSpan<double> destination, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        TensorViews.ValidateDestination(destination);
        foreach (ref var value in destination)
        {
            value = Sample(rng);
        }
    }

    /// <summary>Gets the probability density at <paramref name="x"/>.</summary>
    public double Density(double x)
    {
        return double.IsNaN(x) ? double.NaN : GetDensity(x);
    }

    /// <summary>
    /// Gets the natural logarithm of the probability density at <paramref name="x"/>, with every constant. It stays
    /// finite where <see cref="Density"/> is too small or too large for a <see cref="double"/>.
    /// </summary>
    /// <remarks>
    /// Add these to get the log likelihood of independent values. The result is minus infinity where the density is
    /// exactly zero, and infinity where the density is infinite. It is also minus infinity if the logarithm itself is
    /// below the range of a <see cref="double"/>.
    /// </remarks>
    public double LogDensity(double x)
    {
        return double.IsNaN(x) ? double.NaN : GetLogDensity(x);
    }

    /// <summary>Gets the probability of a value less than or equal to <paramref name="x"/>.</summary>
    public double CumulativeProbability(double x)
    {
        return double.IsNaN(x) ? double.NaN : GetTails(x, 1.0).Lower;
    }

    /// <summary>Gets the probability of a value greater than <paramref name="x"/>.</summary>
    public double UpperProbability(double x)
    {
        return double.IsNaN(x) ? double.NaN : GetTails(x, 1.0).Upper;
    }

    /// <summary>
    /// Gets the value whose <see cref="CumulativeProbability"/> is <paramref name="probability"/>.
    /// </summary>
    /// <remarks>
    /// A quantile too close to zero for a normal number can be zero, and one too large for a <see cref="double"/> is
    /// infinite.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The probability is outside 0 to 1.</exception>
    public double Quantile(double probability)
    {
        ValidateProbability(probability);

        // 1 - p is exact for a p over 0.5.
        return double.IsNaN(probability) ? double.NaN
            : probability <= 0.5 ? GetQuantile(probability, upper: false)
            : GetQuantile(1.0 - probability, upper: true);
    }

    /// <summary>
    /// Gets the value whose <see cref="UpperProbability"/> is <paramref name="probability"/>. This is the critical
    /// value of a one-sided test at that level. For a small p it is more precise than the quantile of 1 - p.
    /// </summary>
    /// <remarks>
    /// A quantile too close to zero for a normal number can be zero, and one too large for a <see cref="double"/> is
    /// infinite.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The probability is outside 0 to 1.</exception>
    public double UpperQuantile(double probability)
    {
        ValidateProbability(probability);

        return double.IsNaN(probability) ? double.NaN
            : probability <= 0.5 ? GetQuantile(probability, upper: true)
            : GetQuantile(1.0 - probability, upper: false);
    }

    private protected abstract double GetDensity(double x);

    /// <summary>Gets the logarithm of the density without calculating the density, which can be out of range.</summary>
    private protected abstract double GetLogDensity(double x);

    /// <summary>
    /// Gets a positive <paramref name="x"/> times its density, times <paramref name="whole"/>. Far from the center the
    /// density alone can be too small for a <see cref="double"/>.
    /// </summary>
    private protected virtual double GetScaledDensity(double x, double whole)
    {
        return x * GetDensity(x) * whole;
    }

    /// <summary>
    /// Gets both tails times <paramref name="whole"/>, which they add up to. It is one, or a power of two that brings
    /// a tail too small for a normal number into range with all its digits.
    /// </summary>
    private protected abstract (double Lower, double Upper) GetTails(double x, double whole);

    /// <summary>Gets the value with a probability from 0 to 0.5 in one tail.</summary>
    private protected abstract double GetQuantile(double probability, bool upper);

    /// <summary>
    /// Fills a span with the same values as repeated calls to <see cref="Sample(IRandomSource)"/>, if there is a faster
    /// way to do that. Otherwise returns false and draws nothing.
    /// </summary>
    private protected virtual bool TrySampleMany(Span<double> destination, IRandomSource rng) => false;

    /// <summary>
    /// Checks degrees of freedom. Over the range allowed, the results are tested and every calculation ends soon.
    /// </summary>
    private protected static double ValidateDegreesOfFreedom(double value, string name)
    {
        return value is >= 0.01 and <= 1e15
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "The value must be between 0.01 and 1e15.");
    }

    /// <summary>
    /// Finds the positive value with <paramref name="probability"/> in one tail, by Newton's method on the logarithms
    /// of both, between limits that each step tightens. Both tails are close to a power of the value far from the
    /// center, which makes the logarithms close to a straight line. A value too small for a normal number gives
    /// zero, and one too large for a <see cref="double"/> gives infinity.
    /// </summary>
    /// <param name="probability">The probability in the tail, from 0 to 0.5.</param>
    /// <param name="upper">Whether the tail is the upper one.</param>
    /// <param name="start">An estimate of the natural logarithm of the value.</param>
    private protected double SolvePositive(double probability, bool upper, double start)
    {
        const double SmallestNormal = DoubleConstants.SmallestNormal;
        const double TwoToThe200 = 1.6069380442589903E+60;

        // The rounding in a tail at either end of the range, which can carry a quantile over it.
        const double Rounding = 1e-12;

        var low = SmallestNormal;
        var high = double.MaxValue;

        if (probability == 0.0)
        {
            return upper ? double.PositiveInfinity : 0.0;
        }

        // Many values share a probability too small for a normal number, so compare it at a larger scale.
        var whole = probability < 1e-280 ? TwoToThe200 : 1.0;
        var target = probability * whole;
        var x = Math.Clamp(Math.Exp(start), low, high);

        while (true)
        {
            var (lowerTail, upperTail) = GetTails(x, whole);
            var tail = upper ? upperTail : lowerTail;

            if (tail == target)
            {
                return x;
            }

            if (upper ? tail < target : tail > target)
            {
                high = x;
            }
            else
            {
                low = x;
            }

            // The step adds to the logarithm of the value.
            var excess = (tail - target) / target;
            var slope = GetScaledDensity(x, whole) / tail;
            var step = GammaFunctions.LogOnePlus(excess) / (upper ? slope : -slope);

            if (Math.Max(Math.Abs(step), Math.Abs(excess)) < 1e-8)
            {
                // Newton's method squares both errors, so this step reaches the last digit.
                var value = x * (1.0 + (step * (1.0 + (0.5 * step))));

                return value > double.MaxValue
                        ? (((x / double.MaxValue) - 1.0 + step) * slope <= Rounding ? double.MaxValue : value)
                    : value < SmallestNormal
                        ? ((1.0 - (x / SmallestNormal) - step) * slope <= Rounding ? SmallestNormal : 0.0)
                    : value;
            }

            if (high <= low * (1.0 + 1e-15))
            {
                return high <= SmallestNormal * (1.0 + 1e-9) ? 0.0
                    : low >= double.MaxValue * (1.0 - 1e-9) ? double.PositiveInfinity
                    : x;
            }

            x *= Math.Exp(step);

            if (!(x > low && x < high))
            {
                x = Math.Sqrt(low) * Math.Sqrt(high);
            }
        }
    }

    private static void ValidateProbability(double probability)
    {
        if (probability is < 0.0 or > 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(probability), probability, "The probability must be between 0 and 1.");
        }
    }
}
