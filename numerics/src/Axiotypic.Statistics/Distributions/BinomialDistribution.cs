// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The distribution of the number of successes in a fixed number of independent trials, each with the same
/// probability of success.
/// </summary>
/// <remarks>
/// For n trials with success probability p, the expected number of successes is np and the variance is np(1 − p).
/// Count one outcome as a success, for example rolling a six.
/// For the formulas, see <see href="https://www.itl.nist.gov/div898/handbook/eda/section3/eda366i.htm">
/// the binomial distribution in the NIST/SEMATECH handbook</see>.
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.Statistics.Distributions;
///
/// var heads = new BinomialDistribution(trials: 3, probability: 0.5);
/// double exactlyTwo = heads.Probability(2);       // 3/8
/// double atLeastTwo = heads.UpperProbability(1);  // 4/8
/// double atMostTwo = heads.CumulativeProbability(2); // 7/8
/// </code>
/// </example>
public sealed class BinomialDistribution : DiscreteDistribution
{
    // The success probability is this many parts of 2 to a power. The power is zero if exact sums do not fit.
    private readonly ulong _parts;
    private readonly int _power;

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
        (_parts, _power) = GetExactParts(trials, probability);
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
        if (_power > 0)
        {
            return GetExact(k).Probability;
        }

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

    private protected override (double Lower, double Upper) GetScaledTails(int k)
    {
        if (_power > 0)
        {
            var (_, lowerTail, upperTail) = GetExact(k);
            return (TailScale * lowerTail, TailScale * upperTail);
        }

        // At each end one tail is a single probability. An exact test can double it or add it to another, so scale it
        // before it can round to zero.
        if (k == 0)
        {
            var none = GetProbabilityOfNone();
            var some = Trials == 1 ? SuccessProbability : GetComplement(none, GetRateOfNone());
            var scaledNone = none >= DoubleConstants.SmallestNormal ? TailScale * none : GetScaledProbabilityOfNone();
            return (scaledNone, TailScale * some);
        }

        if (k == Trials - 1)
        {
            var all = Math.Pow(SuccessProbability, Trials);
            var fewer = GetComplement(all, GetRateOfAll());
            var scaledAll = all >= DoubleConstants.SmallestNormal ? TailScale * all : GetScaledPower(SuccessProbability);
            return (TailScale * fewer, scaledAll);
        }

        // With as many counts up to k as above it, fair trials give two halves. Near there, calculate the difference from
        // a half. Otherwise a rounding could put a tail on the wrong side of it, and that would move the median.
        if (k + 1 == Trials - k && SuccessProbability is >= 0.25 and <= 0.75)
        {
            return GetMiddleTails(k + 1.0);
        }

        // Give each trial a uniform draw, which succeeds if it is below the success probability. More than k succeed
        // when draw k + 1 in order of size is below it, and that draw has a beta distribution.
        var (upper, lower) = new BetaFunction(k + 1.0, Trials - k).Tails(
            SuccessProbability, FailureProbability, GetExcess(Trials + 1.0, k + 1.0), TailScale);
        return (lower, upper);
    }

    /// <summary>
    /// Writes a probability as an integer over a power of two, if the sums in <see cref="GetExact"/> then fit in 128
    /// bits. This holds for up to 120 fair trials, and for up to 60 with a probability of 0.25.
    /// </summary>
    private static (ulong Parts, int Power) GetExactParts(int trials, double probability)
    {
        if (trials == 0 || probability is not (>= 1.0 / (1L << 62) and < 1.0))
        {
            return (0, 0);
        }

        var shift = 52 - Math.ILogB(probability);
        var digits = (ulong)Math.ScaleB(probability, shift);
        var zeros = BitOperations.TrailingZeroCount(digits);
        var power = shift - zeros;

        // The weights add up to 2 to the power times the trials. The next one comes from multiplying by at most the
        // trials and by the parts.
        var bits = (power * (trials + 1L)) + BitOperations.Log2((uint)trials) + 1;
        return bits <= 128 ? (digits >> zeros, power) : (0, 0);
    }

    /// <summary>
    /// Gets the probability of a count, of that or less, and of more, each rounded once. A tail that a
    /// <see cref="double"/> can hold is then exact, so a quantile at it gives the right count.
    /// </summary>
    private (double Probability, double Lower, double Upper) GetExact(int k)
    {
        // Each weight is an integer: the number of ways, times the parts for each success and each failure.
        var failureParts = (1UL << _power) - _parts;
        var weight = UInt128.One;

        for (var i = 0; i < Trials; i++)
        {
            weight *= failureParts;
        }

        var sum = weight;

        for (var i = 0; i < k; i++)
        {
            weight = weight * (ulong)(Trials - i) * _parts / ((ulong)(i + 1) * (UInt128)failureParts);
            sum += weight;
        }

        var bits = _power * Trials;
        return (Scale(weight), Scale(sum), Scale((UInt128.One << bits) - sum));

        double Scale(UInt128 value)
        {
            return Math.ScaleB((double)value, -bits);
        }
    }

    /// <summary>
    /// Gets <see cref="DiscreteDistribution.TailScale"/> times the two tails at the middle count of an odd number of
    /// trials.
    /// </summary>
    /// <param name="half">The number of counts on each side, which is also both shapes of the beta distribution.</param>
    private (double Lower, double Upper) GetMiddleTails(double half)
    {
        // With both shapes equal, the function at p is a half plus or minus half of the one for shapes of a half and the
        // same shape, at (2 p - 1)². See DLMF 8.17.6, https://dlmf.nist.gov/8.17.E6. Here 2 p - 1 is exact.
        var lean = (2.0 * SuccessProbability) - 1.0;
        var square = lean * lean;
        var rest = 4.0 * SuccessProbability * FailureProbability;
        var (difference, smaller) = new BetaFunction(0.5, half).Tails(
            square, rest, (half * square) - (0.5 * rest), TailScale);

        // Halving after removing the scale would round a subnormal tail twice and could move a quantile.
        var small = 0.5 * smaller;
        var large = (0.5 * TailScale) + (0.5 * difference);
        return lean <= 0.0 ? (large, small) : (small, large);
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
        return Trials == 1 ? failure
            : 1.0 - failure == SuccessProbability ? Math.Pow(failure, Trials)
            : Math.Exp(-GetRateOfNone());
    }

    /// <summary>
    /// Gets <see cref="DiscreteDistribution.TailScale"/> times the probability that no trial succeeds, if that is too small
    /// for a normal number.
    /// </summary>
    private double GetScaledProbabilityOfNone()
    {
        var failure = FailureProbability;
        return 1.0 - failure == SuccessProbability
            ? GetScaledPower(failure)
            : GammaFunctions.ScaledExp(-GetRateOfNone(), TailScale, 1.0);
    }

    /// <summary>
    /// Gets <see cref="DiscreteDistribution.TailScale"/> times a probability to the power of the number of trials. Each half
    /// of the power is large enough whenever the result is.
    /// </summary>
    private double GetScaledPower(double probability)
    {
        var half = Trials / 2;
        return TailScale * Math.Pow(probability, half) * Math.Pow(probability, Trials - half);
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
