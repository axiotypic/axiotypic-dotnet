// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The distribution of a count that varies more than a <see cref="PoissonDistribution"/> with the same mean.
/// </summary>
/// <remarks>
/// <para>
/// For mean μ and precision r, the variance is μ + μ² / r. With mean 6 and precision 3 it is 18, and a Poisson count with
/// mean 6 has variance 6. A smaller precision gives more variation. As the precision grows, the probabilities approach
/// those of the Poisson distribution.
/// </para>
/// <para>
/// The count has a Poisson distribution whose own mean varies from one count to the next. That mean has a gamma
/// distribution with shape r and mean μ. For example, some customers call more often than others.
/// </para>
/// <para>
/// If r is an integer, this is also the number of failures before success number r in independent trials that each
/// succeed with probability p = r / (r + μ). It does not count the successes. With a precision of 1 it is a geometric
/// distribution on 0, 1, 2 and so on. For the same distribution in SciPy, pass r as <c>n</c> and this p as <c>p</c> to
/// <c>scipy.stats.nbinom</c>, and leave <c>loc</c> at zero.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.Statistics.Distributions;
///
/// var calls = new NegativeBinomialDistribution(mean: 6, precision: 3);
/// double variance = calls.Variance;                // 18
/// double none = calls.Probability(0);              // 1/27
/// double moreThanTen = calls.UpperProbability(10); // 0.139
/// </code>
/// </example>
public sealed class NegativeBinomialDistribution : DiscreteDistribution
{
    // This is 2¹¹⁵. The logarithm of a probability differs from the Poisson one by about ((k - μ)² - k) / (2 r). Counts and
    // means are at most 2³¹, so from here up that is less than the rounding of a double.
    private const double SmallestPoissonPrecision = 4.153837486827862E+34;

    // Below this precision, a count of more than zero can be unlikely even when the mean is large.
    private const double LargestSmallPrecision = 0.5;

    // The largest count over a smaller precision than this can be too large for a double.
    private const double SmallestShape = 1e-280;

    private readonly PoissonDistribution? _poisson;

    // The probabilities of a success and of a failure in the trials that the remarks describe, and their logarithms. These
    // keep their digits when a probability is too small for a normal number.
    private readonly double _success;
    private readonly double _failure;
    private readonly double _logSuccess;
    private readonly double _logFailure;

    // The negative logarithm of the probability of zero.
    private readonly double _rateOfNone;

    // The precision, if it is an integer and the probability of a success is exact. Otherwise zero.
    private readonly int _exactSuccesses;

    // The exact sums, if the probability of zero is an integer over a power of two.
    private readonly NegativeBinomialSums? _sums;

    /// <summary>Initializes a negative binomial distribution from its mean and its precision.</summary>
    /// <param name="mean">The mean, which can be a fraction. With a mean of zero the count is always zero.</param>
    /// <param name="precision">
    /// The precision, which can be a fraction. Other names for it are the size, the shape and the number of successes. Some
    /// software takes the dispersion instead, which is one over the precision.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The mean is not between 0 and <see cref="int.MaxValue"/>, or the precision is not positive and finite.
    /// </exception>
    public NegativeBinomialDistribution(double mean, double precision)
    {
        Mean = mean is >= 0.0 and <= int.MaxValue
            ? mean
            : throw new ArgumentOutOfRangeException(
                nameof(mean), mean, $"The mean must be between 0 and {int.MaxValue}.");
        Precision = precision is > 0.0 and < double.PositiveInfinity
            ? precision
            : throw new ArgumentOutOfRangeException(
                nameof(precision), precision, "The precision must be positive and finite.");

        if (precision >= SmallestPoissonPrecision)
        {
            _poisson = new PoissonDistribution(mean);
            return;
        }

        var total = precision + mean;
        _success = precision / total;
        _failure = mean / total;
        _logSuccess = GetLogShare(precision, mean);
        _logFailure = GetLogShare(mean, precision);

        // The ratio can be too small for a double when the mean is not.
        _rateOfNone = mean / precision < 1e-16 ? mean : -precision * _logSuccess;

        var isExact = total - precision == mean
            && total - mean == precision
            && Math.FusedMultiplyAdd(_success, total, -precision) == 0.0;

        if (isExact && mean > 0.0)
        {
            _exactSuccesses = double.IsInteger(precision) && precision <= int.MaxValue ? (int)precision : 0;
            _sums = NegativeBinomialSums.Create(precision, _success);
        }
    }

    /// <inheritdoc/>
    public override double Mean { get; }

    /// <summary>Gets the precision. The smaller it is, the more the count varies.</summary>
    public double Precision { get; }

    /// <summary>
    /// Gets the variance, which is the mean plus its square over the precision. It is infinite if that is too large for a
    /// <see cref="double"/>.
    /// </summary>
    public override double Variance
    {
        get
        {
            // Divide first, because the square of a tiny mean would round to zero. When the ratio overflows, the mean is
            // over 1e-16.
            var ratio = Mean / Precision;
            return Mean + (double.IsFinite(ratio) ? Mean * ratio : Mean * Mean / Precision);
        }
    }

    /// <summary>
    /// Gets the square root of the variance. It is finite even when the variance is too large for a <see cref="double"/>.
    /// </summary>
    public override double StandardDeviation
    {
        get
        {
            var variance = Variance;
            return double.IsFinite(variance)
                ? Math.Sqrt(variance)
                : double.Hypot(Math.Sqrt(Mean), Mean / Math.Sqrt(Precision));
        }
    }

    private protected override int? LargestCount => Mean == 0.0 ? 0 : null;

    private protected override double Lean => 1.0 + (2.0 * (Mean / Precision));

    private bool IsFailureNearZero => _failure < DoubleConstants.SmallestNormal;

    /// <summary>
    /// Draws the mean of a Poisson distribution from a gamma distribution, and then a count from that Poisson distribution.
    /// </summary>
    /// <remarks>
    /// The source belongs to the caller. Reusing it continues the stream across distributions. A mean of zero uses none of
    /// it.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="rng"/> is null.</exception>
    /// <exception cref="OverflowException">
    /// The count, or the mean drawn for it, is more than <see cref="int.MaxValue"/>.
    /// </exception>
    public override int Sample(IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        if (Mean == 0.0)
        {
            return 0;
        }

        if (_poisson is not null)
        {
            return _poisson.Sample(rng);
        }

        // A large precision keeps the drawn mean close to the mean. The logarithm of the mean would lose digits, and could
        // put it over the limit. Below one, the ratio or the exponential can be out of range when their product is not.
        var (center, deviation) = rng.NextLogGamma(Precision);
        var mean = Precision >= 1.0
            ? Mean * (center / Precision) * Math.Exp(deviation)
            : Math.Exp(Math.Log(Mean) + Math.Log(center) - Math.Log(Precision) + deviation);
        return mean <= int.MaxValue
            ? rng.NextPoisson(mean)
            : throw new OverflowException("The mean drawn for a negative binomial count is too large for an Int32.");
    }

    private protected override double GetProbability(int k)
    {
        if (_poisson is not null)
        {
            return _poisson.Probability(k);
        }

        if (k == 0)
        {
            return Math.Exp(-_rateOfNone);
        }

        if (Precision < LargestSmallPrecision)
        {
            return GammaFunctions.ScaledExp(GetSmallExponent(k), Precision, k);
        }

        var function = new BetaFunction(Precision, k);
        return IsFailureNearZero
            ? function.FrontAtEnd(_logFailure, isLower: false, 1.0, k)
            : function.Front(_success, _failure, GetExcess(k), 1.0, k);
    }

    private protected override double GetLogProbability(int k)
    {
        if (_poisson is not null)
        {
            return _poisson.LogProbability(k);
        }

        if (k == 0)
        {
            // Subtracting from zero avoids a negative zero.
            return 0.0 - _rateOfNone;
        }

        if (Precision < LargestSmallPrecision)
        {
            return GetSmallExponent(k) + Math.Log(Precision) - Math.Log(k);
        }

        var function = new BetaFunction(Precision, k);
        var exponent = IsFailureNearZero
            ? function.FrontExponentAtEnd(_logFailure, isLower: false)
            : function.FrontExponent(_success, _failure, GetExcess(k));
        return exponent + function.LogScale - Math.Log(k);
    }

    private protected override (double Lower, double Upper) GetScaledTails(int k)
    {
        if (_poisson is not null)
        {
            return _poisson.GetScaledTailsAt(k);
        }

        // Before success number r, fewer than r failures are as likely as r or more if each trial is fair. This holds for
        // more trials than an int can count.
        if (Mean == Precision && k + 1.0 == Precision)
        {
            return (0.5 * TailScale, 0.5 * TailScale);
        }

        if (_sums?.GetTails(k, TailScale) is { } tails)
        {
            return tails;
        }

        // At most k failures come before success number r if the first k + r trials have at least r successes. The binomial
        // distribution also has exact tails, some of which do not fit in the sums above.
        if (_exactSuccesses > 0 && k <= int.MaxValue - _exactSuccesses)
        {
            var successes = new BinomialDistribution(_exactSuccesses + k, _success);
            var (fewer, enough) = successes.GetScaledTailsAt(_exactSuccesses - 1);
            return (enough, fewer);
        }

        if (k == 0)
        {
            return (
                GammaFunctions.ScaledExp(-_rateOfNone, TailScale, 1.0),
                TailScale * GetComplement(Math.Exp(-_rateOfNone), _rateOfNone));
        }

        var next = k + 1.0;

        if (Precision < LargestSmallPrecision && next * _success < 1.0)
        {
            var rate = GetSmallRate(k);
            var lower = Math.Exp(-rate);
            return (TailScale * lower, TailScale * GetComplement(lower, rate));
        }

        // The lower tail is the incomplete beta function with shapes r and k + 1. DLMF 8.17.5 gives the same sum for an
        // integer r, https://dlmf.nist.gov/8.17.E5, and it also holds for a fraction.
        if (Precision < SmallestShape)
        {
            // With the same probability of a success, an upper tail this small is proportional to the precision.
            var (_, tail) = new BetaFunction(SmallestShape, next).Tails(
                _success, _failure, GetExcess(next), TailScale);
            return (TailScale, tail * (Precision / SmallestShape));
        }

        // The probability of a failure has few digits below the smallest normal number. A count over one is then too rare for
        // a double at any precision that reaches this line, so the upper tail rounds to zero without them.
        return new BetaFunction(Precision, next).Tails(_success, _failure, GetExcess(next), TailScale);
    }

    /// <summary>Gets the natural logarithm of a share of a total, from that part and the rest.</summary>
    private static double GetLogShare(double part, double rest)
    {
        var share = part / (part + rest);
        return part >= rest ? -GammaFunctions.LogOnePlus(rest / part)
            : share >= DoubleConstants.SmallestNormal ? Math.Log(share)
            : Math.Log(part) - Math.Log(part + rest);
    }

    /// <summary>
    /// Gets a count times the probability of a success, less the precision times that of a failure. The difference of the
    /// two products would lose digits near the mean.
    /// </summary>
    private double GetExcess(double count)
    {
        return (count - Mean) * _success;
    }

    /// <summary>
    /// Gets the logarithm of the probability of a positive count, less that of the precision over the count.
    /// </summary>
    private double GetSmallExponent(int k)
    {
        return (k * _logFailure) + (Precision * GetLogGrowth(k));
    }

    /// <summary>
    /// Gets the negative logarithm of the probability of <paramref name="k"/> or less, for a small precision and a count far
    /// below the scale of the distribution. The other tail is close to this when it is small, so 1 minus the probability
    /// would lose its digits.
    /// </summary>
    private double GetSmallRate(int k)
    {
        // The power series of the incomplete beta function in the probability of a success, from DLMF 8.17.7 and 8.17.8,
        // https://dlmf.nist.gov/8.17.E7. That probability times the count is below one, so the terms fall fast.
        const double Negligible = 1.0 / (1L << 60);
        var sum = 0.0;
        var term = 1.0;

        for (var n = 1.0; Math.Abs(term) > Negligible; n++)
        {
            term *= (n - 1.0 - k) * _success / n;
            sum += term / (Precision + n);
        }

        return (-Precision * GetLogGrowth(k + 1.0)) - GammaFunctions.LogOnePlus(Precision * sum);
    }

    /// <summary>
    /// Gets <c>ln(Γ(b + r) / (Γ(b) Γ(1 + r))) / r + ln(p)</c> for a precision r and the probability p of a success.
    /// Differences of log gamma values would lose digits for a small precision.
    /// </summary>
    private double GetLogGrowth(double b)
    {
        // The difference of two log gamma values over the distance is the mean of the digamma function between them. That
        // function is smooth here, so ten nodes leave an error below 1e-19. Its main part is ln(b), which nearly cancels
        // ln(p) at times. So collect the two first.
        var rule = GaussLegendreRule.Create(10);
        var sum = 0.0;

        for (var i = 0; i < rule.Nodes.Length; i++)
        {
            var step = 0.5 * Precision * (1.0 + rule.Nodes[i]);
            sum += rule.Weights[i] * (GammaFunctions.LogOnePlus(step / b)
                - GammaFunctions.DigammaError(b + step)
                - GammaFunctions.Digamma(1.0 + step));
        }

        var logOfProduct = _success >= DoubleConstants.SmallestNormal
            ? Math.Log(_success * b)
            : _logSuccess + Math.Log(b);
        return logOfProduct + (0.5 * sum);
    }
}
