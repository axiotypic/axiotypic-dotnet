// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// A probability distribution of a count, which is 0, 1, 2 and so on. Each instance is immutable, so it can be reused
/// and shared between threads.
/// </summary>
/// <remarks>
/// For a random count X, <see cref="Probability"/> gives P(X = k), <see cref="CumulativeProbability"/> gives P(X ≤
/// k), and <see cref="UpperProbability"/> gives P(X &gt; k). Only the first gives the probability of one specific
/// count.
/// Use <see cref="UpperProbability"/> for the upper tail. Subtracting <see cref="CumulativeProbability"/> from 1
/// loses precision when the tail is small.
/// </remarks>
public abstract class DiscreteDistribution
{
    /// <summary>
    /// What two tails add up to until the last step, which is 2⁵¹². It keeps every digit of a tail too small for a normal
    /// number.
    /// </summary>
    internal const double TailScale = 1.3407807929942597E+154;

    private protected DiscreteDistribution()
    {
    }

    /// <summary>Gets the mean.</summary>
    public abstract double Mean { get; }

    /// <summary>Gets the variance.</summary>
    public abstract double Variance { get; }

    /// <summary>Gets the square root of the variance.</summary>
    public virtual double StandardDeviation => Math.Sqrt(Variance);

    /// <summary>Gets the largest count that is possible, or null if there is no limit.</summary>
    private protected abstract int? LargestCount { get; }

    /// <summary>Gets the third central moment over the variance, which says how far the distribution leans.</summary>
    private protected abstract double Lean { get; }

    /// <summary>Draws one count.</summary>
    /// <remarks>The source belongs to the caller. Reusing it continues the stream across distributions.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
    /// <exception cref="OverflowException">The count is more than <see cref="int.MaxValue"/>.</exception>
    public abstract int Sample(IRandomSource rng);

    /// <summary>Draws the same counts as <paramref name="count"/> calls to <see cref="Sample(IRandomSource)"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of draws is negative.</exception>
    /// <exception cref="OverflowException">A count is more than <see cref="int.MaxValue"/>.</exception>
    public int[] Sample(int count, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var values = new int[count];
        Sample(values, rng);
        return values;
    }

    /// <summary>Fills a span with the same counts as repeated calls to <see cref="Sample(IRandomSource)"/>.</summary>
    /// <remarks>If a draw throws, earlier counts remain in the destination.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
    /// <exception cref="OverflowException">A count is more than <see cref="int.MaxValue"/>.</exception>
    public void Sample(Span<int> destination, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        foreach (ref var value in destination)
        {
            value = Sample(rng);
        }
    }

    /// <summary>
    /// Fills a tensor in row-major order with the same counts as repeated calls to <see cref="Sample(IRandomSource)"/>.
    /// </summary>
    /// <remarks>If a draw throws, earlier counts remain in the destination.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
    /// <exception cref="NumericsArgumentException">Multiple elements share a destination.</exception>
    /// <exception cref="OverflowException">A count is more than <see cref="int.MaxValue"/>.</exception>
    [OverloadResolutionPriority(-1)]
    public void Sample(TensorSpan<int> destination, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        TensorViews.ValidateDestination(destination);
        foreach (ref var value in destination)
        {
            value = Sample(rng);
        }
    }

    /// <summary>Gets the probability of exactly <paramref name="k"/>, which is zero for a count that is not possible.</summary>
    public double Probability(int k)
    {
        return IsPossible(k) ? GetProbability(k) : 0.0;
    }

    /// <summary>
    /// Returns the natural logarithm of the probability of exactly <paramref name="k"/>. It can stay finite when
    /// <see cref="Probability"/> rounds to zero.
    /// </summary>
    /// <remarks>
    /// Add these to get the log likelihood of independent counts. The result is minus infinity for a count that is not
    /// possible.
    /// </remarks>
    public double LogProbability(int k)
    {
        return IsPossible(k) ? GetLogProbability(k) : double.NegativeInfinity;
    }

    /// <summary>Gets the probability of <paramref name="k"/> or less.</summary>
    public double CumulativeProbability(int k)
    {
        return GetTailsAt(k).Lower;
    }

    /// <summary>
    /// Gets the probability of a count greater than <paramref name="k"/>. For a positive count, pass
    /// <paramref name="k"/> - 1 to include <paramref name="k"/> itself.
    /// </summary>
    public double UpperProbability(int k)
    {
        return GetTailsAt(k).Upper;
    }

    /// <summary>
    /// Gets the smallest count whose <see cref="CumulativeProbability"/> is at least <paramref name="probability"/>.
    /// </summary>
    /// <remarks>
    /// The cumulative probability increases in steps, so it can jump past the requested probability. For two fair coin
    /// tosses the chance of at most one head is 0.75, making 1 the quantile for both 0.5 and 0.75.
    /// The quantile of 0 is 0 by convention. The quantile of 1 is the largest possible count
    /// if there is one.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The probability is NaN or outside 0 to 1.</exception>
    /// <exception cref="OverflowException">
    /// The quantile is more than <see cref="int.MaxValue"/>, or the probability is 1 and there is no largest count.
    /// </exception>
    public int Quantile(double probability)
    {
        ValidateProbability(probability);
        return probability == 0.0 ? 0
            : probability == 1.0 ? GetLargestCount()
            : FindCount(probability, upper: false);
    }

    /// <summary>
    /// Gets the smallest count whose <see cref="UpperProbability"/> is at most <paramref name="probability"/>. For a
    /// small p it is more precise than the quantile of 1 - p.
    /// </summary>
    /// <remarks>
    /// The upper quantile of 1 is 0 by convention. The upper quantile of 0 is the largest possible count
    /// if there is one.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The probability is NaN or outside 0 to 1.</exception>
    /// <exception cref="OverflowException">
    /// The quantile is more than <see cref="int.MaxValue"/>, or the probability is 0 and there is no largest count.
    /// </exception>
    public int UpperQuantile(double probability)
    {
        ValidateProbability(probability);
        return probability == 1.0 ? 0
            : probability == 0.0 ? GetLargestCount()
            : FindCount(probability, upper: true);
    }

    /// <summary>Gets the probability of a count from 0 to <see cref="LargestCount"/>.</summary>
    private protected abstract double GetProbability(int k);

    /// <summary>
    /// Gets the logarithm of the probability of a count from 0 to <see cref="LargestCount"/>, without calculating the
    /// probability, which can be too small.
    /// </summary>
    private protected abstract double GetLogProbability(int k);

    /// <summary>
    /// Gets <see cref="TailScale"/> times the probability of any count or less, and of more. Add or double tails before
    /// removing the scale. Otherwise each could round to zero when the result does not.
    /// </summary>
    internal (double Lower, double Upper) GetScaledTailsAt(int k)
    {
        return k < 0 ? (0.0, TailScale)
            : k >= LargestCount ? (TailScale, 0.0)
            : GetScaledTails(k);
    }

    /// <summary>
    /// Gets <see cref="TailScale"/> times the probability of a count or less, and of more, for a count from 0 to one
    /// below <see cref="LargestCount"/>.
    /// </summary>
    private protected abstract (double Lower, double Upper) GetScaledTails(int k);

    /// <summary>Gets 1 minus a probability, from the probability and its negative logarithm.</summary>
    private protected static double GetComplement(double probability, double rate)
    {
        return probability <= 0.5 ? 1.0 - probability : GammaFunctions.OneMinusExpNegative(rate);
    }

    private static void ValidateProbability(double probability)
    {
        if (probability is not (>= 0.0 and <= 1.0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(probability), probability, "The probability must be between 0 and 1.");
        }
    }

    private bool IsPossible(int k)
    {
        return k >= 0 && !(k > LargestCount);
    }

    private (double Lower, double Upper) GetTailsAt(int k)
    {
        var (lower, upper) = GetScaledTailsAt(k);
        return (lower / TailScale, upper / TailScale);
    }

    private int GetLargestCount()
    {
        return LargestCount ?? throw new OverflowException("The distribution has no largest count.");
    }

    /// <summary>
    /// Finds the smallest count whose tail reaches a probability between 0 and 1. If several tails round to the
    /// same probability, the first qualifying count wins.
    /// </summary>
    private int FindCount(double probability, bool upper)
    {
        // Every count up to low falls short, and high reaches the probability or is one more than any int.
        var low = -1L;
        var high = (LargestCount ?? int.MaxValue) + 1L;
        var k = EstimateCount(probability, upper, high - 1);
        var step = 1L;

        while (true)
        {
            var (lowerTail, upperTail) = GetTailsAt((int)k);

            // Step away from the estimate, twice as far each time, until the answer is between two counts.
            if (upper ? upperTail <= probability : lowerTail >= probability)
            {
                high = k;
                k -= step;
            }
            else
            {
                low = k;
                k += step;
            }

            if (high - low == 1)
            {
                return high <= int.MaxValue
                    ? (int)high
                    : throw new OverflowException("The quantile is too large for an Int32.");
            }

            step *= 2;

            if (k <= low || k >= high)
            {
                k = low + ((high - low) / 2);
            }
        }
    }

    /// <summary>
    /// Estimates a quantile from the normal distribution with the same mean and variance. The first term of Cornish and
    /// Fisher's expansion corrects it for a distribution that leans to one side.
    /// </summary>
    private long EstimateCount(double probability, bool upper, long largest)
    {
        // 1 - p is exact for a p over 0.5.
        var isInUpperTail = upper == (probability <= 0.5);
        var z = NormalFunctions.UpperQuantile(Math.Min(probability, 1.0 - probability));
        var center = Mean + ((isInUpperTail ? z : -z) * StandardDeviation) + (Lean * ((z * z) - 1.0) / 6.0);
        return (long)Math.Clamp(Math.Ceiling(center - 0.5), 0.0, largest);
    }
}
