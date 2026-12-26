// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// The Poisson distribution, which the number of events in a fixed time follows when they happen independently and at a
/// constant average rate.
/// </summary>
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

    private protected override (double Lower, double Upper) GetTails(int k)
    {
        if (k == 0)
        {
            return GetTailsAtZero();
        }

        // More than k events in a fixed time means that event k + 1 comes before its end, and the wait for that event
        // follows a gamma distribution. The scale keeps every digit of a tail too small for a normal number until the
        // last step.
        const double Scale = 1.3407807929942597E+154; // 2⁵¹²
        var shape = k + 1.0;
        var (upper, lower) = GammaFunctions.Tails(
            2.0 * shape, 2.0 * Mean, GammaFunctions.StirlingError(shape), Scale);
        return (lower / Scale, upper / Scale);
    }

    private (double Lower, double Upper) GetTailsAtZero()
    {
        var lower = Math.Exp(-Mean);

        // This is 1 - exp(-µ). Near zero the subtraction would lose digits. Below 1e-8 the third term of the series,
        // µ³ / 6, is too small to matter.
        var upper = lower <= 0.5 ? 1.0 - lower
            : Mean < 1e-8 ? Mean - (0.5 * Mean * Mean)
            : 2.0 * Math.Sinh(0.5 * Mean) * Math.Exp(-0.5 * Mean);
        return (lower, upper);
    }
}
