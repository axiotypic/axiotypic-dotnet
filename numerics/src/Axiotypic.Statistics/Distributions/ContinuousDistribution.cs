// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// A continuous probability distribution. Each instance is immutable, so it can be reused and shared between threads.
/// </summary>
/// <remarks>
/// For a random value X, <see cref="Density"/> gives the height of the curve. The area under the curve up to x
/// gives <see cref="CumulativeProbability"/>, or P(X ≤ x). <see cref="Quantile"/> works backward from a
/// probability to a value of x. For example, the 0.5 quantile is the median.
/// Use <see cref="UpperProbability"/> for a small upper tail. Subtracting <see cref="CumulativeProbability"/> from
/// one can lose all its digits. A NaN value or quantile probability gives NaN. An interval level must be finite.
/// </remarks>
public abstract class ContinuousDistribution
{
    /// <summary>The smallest shape of a gamma or beta distribution.</summary>
    internal const double SmallestShape = 0.005;

    /// <summary>The largest shape of a gamma or beta distribution.</summary>
    internal const double LargestShape = 5e14;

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

    /// <summary>Gets the lower limit of the values, which is negative infinity if they have none.</summary>
    public abstract double Minimum { get; }

    /// <summary>Gets the upper limit of the values, which is positive infinity if they have none.</summary>
    public abstract double Maximum { get; }

    /// <summary>Draws one value by applying the quantile function to an open-interval uniform draw.</summary>
    /// <remarks>
    /// The source belongs to the caller. Reusing it continues the stream across distributions.
    /// A value can be zero or infinite where <see cref="Quantile"/> says so.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
    public double Sample(IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        return Quantile(rng.NextOpenDouble());
    }

    /// <summary>Draws the same values as <paramref name="count"/> calls to <see cref="Sample(IRandomSource)"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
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
    /// <remarks>If the source throws, the destination keeps the preceding draws.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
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
    /// <remarks>If the source throws, the destination keeps the preceding draws.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
    /// <exception cref="NumericsArgumentException">Multiple elements share a destination.</exception>
    [OverloadResolutionPriority(-1)]
    public void Sample(TensorSpan<double> destination, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        TensorViews.ValidateDestination(destination);
        if (destination.IsDense && destination.FlattenedLength is >= VectorKernels.MinimumLength and <= int.MaxValue
            && destination.Rank <= 32)
        {
            // A dense tensor has the same logical order as a span, so it can use the same block sampler.
            Span<nint> start = stackalloc nint[destination.Rank];
            start.Clear();
            Sample(destination.GetSpan(start, (int)destination.FlattenedLength), rng);
            return;
        }

        foreach (ref var value in destination)
        {
            value = Sample(rng);
        }
    }

    /// <summary>Gets the probability density at <paramref name="x"/>.</summary>
    /// <remarks>
    /// Density is probability per unit of x and can exceed one. The probability of any one exact value is zero. Use
    /// <see cref="ProbabilityBetween"/> to find the area under the curve over an interval.
    /// </remarks>
    public double Density(double x)
    {
        return double.IsNaN(x) ? double.NaN : GetDensity(x);
    }

    /// <summary>
    /// Returns the natural logarithm of the density at <paramref name="x"/>, including the normalization constant. It
    /// can remain finite when <see cref="Density"/> underflows or overflows.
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

    /// <summary>Gets the probability of a value between <paramref name="lower"/> and <paramref name="upper"/>.</summary>
    /// <remarks>
    /// In either tail this avoids subtracting probabilities close to one. If the ends are very close together, even
    /// the smaller tails can nearly cancel. The exponential distribution calculates the probability directly.
    /// </remarks>
    /// <param name="lower">The lower value, which can be negative infinity.</param>
    /// <param name="upper">The upper value, which can be positive infinity.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="upper"/> is below <paramref name="lower"/>.
    /// </exception>
    public double ProbabilityBetween(double lower, double upper)
    {
        if (upper < lower)
        {
            throw new ArgumentOutOfRangeException(
                nameof(upper), upper, "The upper value must not be below the lower one.");
        }

        if (double.IsNaN(lower) || double.IsNaN(upper))
        {
            return double.NaN;
        }

        return lower == upper ? 0.0 : GetProbabilityBetween(lower, upper);
    }

    /// <summary>
    /// Gets the range that holds a value with probability <paramref name="level"/>, and leaves out the same probability
    /// on each side.
    /// </summary>
    /// <remarks>
    /// For example, a central 95% interval runs from the 2.5th percentile to the 97.5th percentile. It describes draws
    /// from this distribution. A confidence interval for an estimated parameter answers a different question.
    /// For an asymmetric distribution a shorter interval may contain the same probability. A level near zero gives a
    /// range so close to the median that few digits of its width are left. If none are left, both ends are the median.
    /// </remarks>
    /// <param name="level">The probability, such as 0.9 for a range with 5% below it and 5% above it. It must be between
    /// 0 and 1, exclusive.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside the open interval (0, 1).</exception>
    public (double Lower, double Upper) GetInterval(double level)
    {
        StudentTInference.ValidateLevel(level);
        return GetCentralRange(level);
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
    /// Gets the value with probability <paramref name="probability"/> above it. This is the critical value for an
    /// upper-tail test. For small p this is more precise than computing the quantile of <c>1 - p</c>.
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

    /// <summary>Adds up the log densities of values that are not NaN.</summary>
    private protected double SumLogDensities(ReadOnlySpan<double> values)
    {
        var sum = new NeumaierSum<double>();
        foreach (var value in values)
        {
            sum.Add(GetLogDensity(value));
        }

        return sum.GetSum();
    }

    private protected abstract double GetDensity(double x);

    /// <summary>Gets the range for <see cref="GetInterval"/>, with a level between 0 and 1.</summary>
    private protected virtual (double Lower, double Upper) GetCentralRange(double level)
    {
        var tail = 0.5 * (1.0 - level);
        var lower = GetQuantile(tail, upper: false);
        var upper = GetQuantile(tail, upper: true);

        if (lower < upper)
        {
            return (lower, upper);
        }

        // The range is narrower than the rounding of its ends, which can then be in the wrong order.
        var median = GetQuantile(0.5, upper: false);
        return (median, median);
    }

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

    /// <summary>Gets the probability between two distinct, ordered values.</summary>
    private protected virtual double GetProbabilityBetween(double lower, double upper)
    {
        var below = GetTails(lower, 1.0);
        var above = GetTails(upper, 1.0);
        var probability = below.Upper < below.Lower ? below.Upper - above.Upper
            : above.Lower < above.Upper ? above.Lower - below.Lower
            : 1.0 - below.Lower - above.Upper;

        // Rounding can reverse two nearly equal tails.
        return Math.Max(probability, 0.0);
    }

    /// <summary>Gets the value with a probability from 0 to 0.5 in one tail.</summary>
    private protected abstract double GetQuantile(double probability, bool upper);

    /// <summary>
    /// Fills a span with the same values as repeated calls to <see cref="Sample(IRandomSource)"/>, if there is a faster
    /// way to do that. Otherwise returns false and draws nothing.
    /// </summary>
    private protected virtual bool TrySampleMany(Span<double> destination, IRandomSource rng) => false;

    /// <summary>
    /// Gets whether the distributions accept these degrees of freedom. Over this range the results are tested and every
    /// calculation ends soon.
    /// </summary>
    internal static bool AcceptsDegreesOfFreedom(double value) => value is >= 0.01 and <= 1e15;

    /// <summary>Checks degrees of freedom.</summary>
    private protected static double ValidateDegreesOfFreedom(double value, string name)
    {
        return AcceptsDegreesOfFreedom(value)
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "The value must be between 0.01 and 1e15.");
    }

    /// <summary>
    /// Checks a shape of a gamma or beta distribution. The range is half of the one for degrees of freedom, because half
    /// the degrees of freedom of a chi-squared distribution is its shape.
    /// </summary>
    private protected static double ValidateShape(double value, string name)
    {
        return value is >= SmallestShape and <= LargestShape
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "The value must be between 0.005 and 5e14.");
    }

    /// <summary>Checks that a sample to fit has a value, and that every value is finite.</summary>
    private protected static void ValidateSample(ReadOnlySpan<double> values, string name)
    {
        EmptySequenceException.ThrowIfEmpty(values);

        if (!VectorKernels.AllFinite(values))
        {
            throw new NumericsArgumentException("Every value must be finite.", name);
        }
    }

    private protected static double ValidatePositive(double value, string name)
    {
        return value > 0.0 && double.IsFinite(value)
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "The value must be positive and finite.");
    }

    /// <summary>
    /// Gets a small probability times a ratio and a scale. This is the quantile of a distribution whose density is flat
    /// near zero.
    /// </summary>
    private protected static double GetQuantileNearZero(double probability, double ratio, double scale)
    {
        const int Shift = 100;

        // A subnormal number has few digits, so round to one only at the end.
        return probability < 1e-300
            ? Math.ScaleB(Math.ScaleB(probability, Shift) * ratio * scale, -Shift)
            : probability * ratio * scale;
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
