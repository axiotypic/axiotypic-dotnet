// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The distribution of the number of events in a fixed time when they occur independently at a constant average rate.
/// </summary>
/// <remarks>
/// Supply the expected count over the whole interval. For an average of three arrivals per hour, the count in two
/// hours has mean 6 and variance 6. Use <see cref="ExponentialDistribution"/> for the wait until the next arrival.
/// For the formulas, see <see href="https://www.itl.nist.gov/div898/handbook/eda/section3/eda366j.htm">
/// the Poisson distribution in the NIST/SEMATECH handbook</see>.
/// </remarks>
public sealed class PoissonDistribution : DiscreteDistribution
{
    /// <summary>Initializes a Poisson distribution from its mean, which can be a fraction.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The mean is not between 0 and <see cref="int.MaxValue"/>.</exception>
    public PoissonDistribution(double mean)
    {
        Mean = mean is >= 0.0 and <= int.MaxValue
            ? mean
            : throw new ArgumentOutOfRangeException(
                nameof(mean), mean, $"The mean must be between 0 and {int.MaxValue}.");
    }

    /// <summary>Fits a Poisson distribution to independent counts by maximum likelihood.</summary>
    /// <remarks>
    /// <para>
    /// This estimates the only parameter, which is the mean of the counts. Each count must cover the same length of time, or
    /// the same amount of whatever the events occur in.
    /// </para>
    /// <para>
    /// If every count is zero, so is the mean, and the status is <see cref="DistributionFitStatus.Boundary"/>. If a count is
    /// negative, the status is <see cref="DistributionFitStatus.OutsideSupport"/>.
    /// </para>
    /// </remarks>
    /// <param name="counts">The counts, in any order.</param>
    /// <exception cref="EmptySequenceException">There are no counts.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics.Distributions;
    ///
    /// var fit = PoissonDistribution.Fit([1, 2, 3]);
    /// double mean = fit.Distribution.Mean; // 2
    /// </code>
    /// </example>
    public static DistributionFit<PoissonDistribution> Fit(ReadOnlySpan<int> counts)
    {
        return FitCounts(counts, nameof(counts));
    }

    /// <summary>
    /// Fits a Poisson distribution to independent counts that are stored as <see cref="double"/> values, by maximum
    /// likelihood.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This gives the same result as the overload for <see cref="int"/> values. It does not round. If a count is negative or has
    /// a fraction, the status is <see cref="DistributionFitStatus.OutsideSupport"/>. A fraction often means that the values
    /// are rates or averages, which do not have a Poisson distribution.
    /// </para>
    /// <para>
    /// If every value is a possible count and one is above <see cref="int.MaxValue"/>, the status is
    /// <see cref="DistributionFitStatus.OutOfRange"/>. If every count is zero, it is
    /// <see cref="DistributionFitStatus.Boundary"/>.
    /// </para>
    /// </remarks>
    /// <param name="counts">The counts, in any order.</param>
    /// <exception cref="EmptySequenceException">There are no counts.</exception>
    /// <exception cref="NumericsArgumentException">A count is NaN or infinite.</exception>
    public static DistributionFit<PoissonDistribution> Fit(ReadOnlySpan<double> counts)
    {
        return FitCounts(counts, nameof(counts));
    }

    /// <inheritdoc/>
    public override double Mean { get; }

    /// <summary>Gets the variance, which equals the mean.</summary>
    public override double Variance => Mean;

    private protected override int? LargestCount => Mean == 0.0 ? 0 : null;

    private protected override double Lean => 1.0;

    /// <summary>Draws the same count as <see cref="RandomSourceExtensions.NextPoisson"/>.</summary>
    /// <inheritdoc/>
    public override int Sample(IRandomSource rng)
    {
        return rng.NextPoisson(Mean);
    }

    private protected override double GetProbability(int k)
    {
        return k == 0
            ? Math.Exp(-Mean)
            : GammaFunctions.Front(2.0 * k, 2.0 * Mean, GammaFunctions.StirlingError(k), 1.0);
    }

    private protected override double GetLogProbability(int k)
    {
        // This is the form of Loader (2000), Fast and accurate computation of binomial probabilities. Every part has the
        // same sign, so none cancels. Subtracting from zero avoids a negative zero.
        return k == 0
            ? 0.0 - Mean
            : -GammaFunctions.HalfScaledDeviance(2.0 * Mean, 2.0 * k)
                - GammaFunctions.StirlingError(k)
                - NormalFunctions.LogSqrtTwoPi
                - (0.5 * Math.Log(k));
    }

    private protected override (double Lower, double Upper) GetScaledTails(int k)
    {
        if (k == 0)
        {
            var none = Math.Exp(-Mean);
            return (TailScale * none, TailScale * GetComplement(none, Mean));
        }

        // More than k events in a fixed time means that event k + 1 comes before its end, and the wait for that event
        // follows a gamma distribution.
        var shape = k + 1.0;
        var (upper, lower) = GammaFunctions.Tails(
            2.0 * shape, 2.0 * Mean, GammaFunctions.StirlingError(shape), TailScale);
        return (lower, upper);
    }

    private static DistributionFit<PoissonDistribution> FitCounts<T>(ReadOnlySpan<T> counts, string name)
        where T : struct, INumber<T>
    {
        EmptySequenceException.ThrowIfEmpty(counts);
        var isPossible = true;
        var isInRange = true;
        var total = 0L;

        foreach (var count in counts)
        {
            if (!T.IsFinite(count))
            {
                throw new NumericsArgumentException("Every count must be finite.", name);
            }

            if (count < T.Zero || !T.IsInteger(count))
            {
                isPossible = false;
            }
            else if (count > T.CreateChecked(int.MaxValue))
            {
                isInRange = false;
            }
            else
            {
                // A span has at most int.MaxValue counts, so their total fits.
                total += int.CreateTruncating(count);
            }
        }

        if (!isPossible || !isInRange)
        {
            return new(isPossible ? DistributionFitStatus.OutOfRange : DistributionFitStatus.OutsideSupport, counts.Length);
        }

        // A double rounds a larger total. The mean of the largest counts could then be above the largest that is allowed.
        var mean = total <= 1L << 53 ? (double)total / counts.Length : ExactUnits.Divide(total, counts.Length);
        var distribution = new PoissonDistribution(mean);
        var logLikelihood = new NeumaierSum<double>();

        foreach (var count in counts)
        {
            logLikelihood.Add(distribution.GetLogProbability(int.CreateTruncating(count)));
        }

        return new(distribution, logLikelihood.GetSum(), counts.Length, isAtBoundary: total == 0);
    }
}
