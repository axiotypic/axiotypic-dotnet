// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// The binomial distribution, which the number of successes in a fixed number of trials follows when the trials are
/// independent and each succeeds with the same probability.
/// </summary>
public sealed class BinomialDistribution : DiscreteDistribution
{
    /// <summary>Initializes a binomial distribution.</summary>
    /// <param name="trials">The number of trials, which can be zero.</param>
    /// <param name="probability">The probability that a trial succeeds, from 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The number of trials is negative, or the probability is NaN or outside 0 to 1.
    /// </exception>
    public BinomialDistribution(int trials, double probability)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(trials);
        Trials = trials;
        SuccessProbability = probability is >= 0.0 and <= 1.0
            ? probability
            : throw new ArgumentOutOfRangeException(
                nameof(probability), probability, "The probability must be between 0 and 1.");
    }

    /// <summary>Gets the number of trials.</summary>
    public int Trials { get; }

    /// <summary>Gets the probability that a trial succeeds.</summary>
    public double SuccessProbability { get; }

    /// <inheritdoc/>
    public override double Mean => Trials * SuccessProbability;

    /// <inheritdoc/>
    public override double Variance => Mean * FailureProbability;

    private protected override int? LargestCount => SuccessProbability == 0.0 ? 0 : Trials;

    private protected override double Lean => 1.0 - (2.0 * SuccessProbability);

    // This is exact from a half up. Below, it can round, and a large number of trials would magnify what it loses.
    private double FailureProbability => 1.0 - SuccessProbability;

    /// <summary>Draws the same count as <see cref="RandomSourceExtensions.NextBinomial"/>.</summary>
    /// <inheritdoc/>
    public override int Sample(IRandomSource rng)
    {
        return rng.NextBinomial(Trials, SuccessProbability);
    }

    private protected override double GetProbability(int k)
    {
        if (k == 0)
        {
            return GetProbabilityOfNone();
        }

        if (k == Trials)
        {
            return Math.Pow(SuccessProbability, Trials);
        }

        var failures = (double)(Trials - k);
        return new BetaFunction(k, failures).Front(
            SuccessProbability, FailureProbability, GetExcess(Trials, k), Trials / failures / k);
    }

    private protected override double GetLogProbability(int k)
    {
        // Subtracting from zero avoids a negative zero.
        if (k == 0)
        {
            return 0.0 - GetRateOfNone();
        }

        if (k == Trials)
        {
            return 0.0 - GetRateOfAll();
        }

        // The product of the trials and a probability too small for a normal number would lose digits. Its logarithm
        // has them.
        var failures = (double)(Trials - k);
        var function = new BetaFunction(k, failures);
        var exponent = SuccessProbability < DoubleConstants.SmallestNormal
            ? function.FrontExponentAtEnd(Math.Log(SuccessProbability), isLower: true)
            : function.FrontExponent(SuccessProbability, FailureProbability, GetExcess(Trials, k));
        return exponent + function.LogScale - Math.Log(k * (failures / Trials));
    }

    private protected override (double Lower, double Upper) GetTails(int k)
    {
        // At each end one tail is a single probability.
        if (k == 0)
        {
            var none = GetProbabilityOfNone();
            return (none, Trials == 1 ? SuccessProbability : GetComplement(none, GetRateOfNone()));
        }

        if (k == Trials - 1)
        {
            var all = Math.Pow(SuccessProbability, Trials);
            return (GetComplement(all, GetRateOfAll()), all);
        }

        // The two tails mirror each other here, so each is a half. Rounding would move the median.
        var excess = GetExcess(Trials + 1.0, k + 1.0);
        if (excess == 0.0 && SuccessProbability == 0.5)
        {
            return (0.5, 0.5);
        }

        // Give each trial a uniform draw, which succeeds if it is below the success probability. More than k succeed
        // when draw k + 1 in order of size is below it, and that draw has a beta distribution.
        var (upper, lower) = new BetaFunction(k + 1.0, Trials - k).Tails(
            SuccessProbability, FailureProbability, excess, TailScale);
        return (lower / TailScale, upper / TailScale);
    }

    /// <summary>
    /// Gets a number of trials times the success probability, less a count. It rounds once, so it keeps its digits when
    /// the two are close.
    /// </summary>
    private double GetExcess(double trials, double count)
    {
        return Math.FusedMultiplyAdd(trials, SuccessProbability, -count);
    }

    private double GetProbabilityOfNone()
    {
        var failure = FailureProbability;
        return 1.0 - failure == SuccessProbability ? Math.Pow(failure, Trials) : Math.Exp(-GetRateOfNone());
    }

    /// <summary>Gets the negative logarithm of the probability that no trial succeeds.</summary>
    private double GetRateOfNone()
    {
        // Without trials this would multiply zero by infinity if the success probability is 1.
        return Trials == 0 ? 0.0 : 0.0 - (Trials * GammaFunctions.LogOnePlus(-SuccessProbability));
    }

    /// <summary>Gets the negative logarithm of the probability that every trial succeeds.</summary>
    private double GetRateOfAll()
    {
        return 0.0 - (Trials * Math.Log(SuccessProbability));
    }
}
