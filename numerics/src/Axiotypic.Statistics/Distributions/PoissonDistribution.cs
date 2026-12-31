// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
}
