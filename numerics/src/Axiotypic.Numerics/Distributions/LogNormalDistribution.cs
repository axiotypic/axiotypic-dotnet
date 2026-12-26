// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// The log-normal distribution, for an amount that is always positive and whose natural logarithm follows a normal
/// distribution. It leans to the right: a value far above the median is more likely than one as far below it.
/// </summary>
/// <remarks>
/// Both parameters describe the logarithm of the amount and not the amount itself. With <see cref="LogMean"/> μ and
/// <see cref="LogStandardDeviation"/> σ, the median of the amount is exp(μ), its mean is exp(μ + σ² / 2) and its
/// variance is (exp(σ²) - 1) exp(2μ + σ²). To start from the mean and standard deviation of the amount, use
/// <see cref="FromMeanAndStandardDeviation"/>.
/// </remarks>
public sealed class LogNormalDistribution : ContinuousDistribution
{
    /// <summary>Initializes a log-normal distribution from the mean and standard deviation of the logarithm.</summary>
    /// <param name="logMean">The mean of the natural logarithm of the amount, which can be negative.</param>
    /// <param name="logStandardDeviation">The standard deviation of the natural logarithm of the amount.</param>
    /// <exception cref="ArgumentOutOfRangeException">The mean is not finite, or the standard deviation is not positive
    /// and finite.</exception>
    public LogNormalDistribution(double logMean, double logStandardDeviation)
    {
        if (!double.IsFinite(logMean))
        {
            throw new ArgumentOutOfRangeException(nameof(logMean), logMean, "The value must be finite.");
        }

        if (!(logStandardDeviation > 0.0 && double.IsFinite(logStandardDeviation)))
        {
            throw new ArgumentOutOfRangeException(
                nameof(logStandardDeviation), logStandardDeviation, "The value must be positive and finite.");
        }

        LogMean = logMean;
        LogStandardDeviation = logStandardDeviation;
    }

    /// <summary>Gets the mean of the natural logarithm of the amount.</summary>
    public double LogMean { get; }

    /// <summary>Gets the standard deviation of the natural logarithm of the amount.</summary>
    public double LogStandardDeviation { get; }

    /// <summary>
    /// Gets the mean of the amount, which is infinite if it is too large for a <see cref="double"/>, and can be zero
    /// if it is too small for a normal number.
    /// </summary>
    public override double Mean => ExpOfSum(LogMean, 0.5 * LogStandardDeviation, LogStandardDeviation);

    /// <summary>
    /// Gets the variance of the amount, which is infinite if it is too large for a <see cref="double"/>, and can be
    /// zero if it is too small for a normal number.
    /// </summary>
    public override double Variance
    {
        get
        {
            var deviation = StandardDeviation;
            return deviation * deviation;
        }
    }

    /// <summary>
    /// Gets the standard deviation of the amount, which is infinite if it is too large for a <see cref="double"/>, and
    /// can be zero if it is too small for a normal number.
    /// </summary>
    public override double StandardDeviation
    {
        get
        {
            // This is exp(μ + σ²) √(1 - exp(-σ²)). The hyperbolic tangent of σ² / 2 keeps the digits that the
            // subtraction loses for a small σ.
            var square = LogStandardDeviation * LogStandardDeviation;
            var share = LogStandardDeviation < 1e-8
                ? LogStandardDeviation
                : Math.Sqrt(Math.Tanh(0.5 * square) * (1.0 + Math.Exp(-square)));

            var whole = ExpOfSum(LogMean, LogStandardDeviation, LogStandardDeviation);

            if (!double.IsInfinity(whole))
            {
                return whole * share;
            }

            // A small share can bring the exponential back into range. So start with the share, and multiply it by the
            // fourth root of the exponential four times.
            var root = ExpOfSum(0.25 * LogMean, 0.25 * LogStandardDeviation, LogStandardDeviation);
            return share * root * root * root * root;
        }
    }

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    /// <summary>
    /// Creates the distribution of an amount from the mean and standard deviation of the amount itself, and not of its
    /// logarithm.
    /// </summary>
    /// <remarks>
    /// With a mean m and a standard deviation s, σ² is ln(1 + (s / m)²) and μ is ln(m) - σ² / 2. The
    /// <see cref="Mean"/> and <see cref="StandardDeviation"/> of the result can differ from the arguments in their last
    /// digits, because both parameters are rounded.
    /// </remarks>
    /// <param name="mean">The mean of the amount.</param>
    /// <param name="standardDeviation">The standard deviation of the amount.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is not positive and finite, or the standard deviation is so
    /// much smaller than the mean that their ratio is zero in a <see cref="double"/>.</exception>
    public static LogNormalDistribution FromMeanAndStandardDeviation(double mean, double standardDeviation)
    {
        if (!(mean > 0.0 && double.IsFinite(mean)))
        {
            throw new ArgumentOutOfRangeException(nameof(mean), mean, "The value must be positive and finite.");
        }

        if (!(standardDeviation > 0.0 && double.IsFinite(standardDeviation)))
        {
            throw new ArgumentOutOfRangeException(
                nameof(standardDeviation), standardDeviation, "The value must be positive and finite.");
        }

        var ratio = standardDeviation / mean;

        if (ratio == 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(standardDeviation), standardDeviation, "The value is too small for this mean.");
        }

        // The square of the ratio can overflow, or be too small to hold or to change the result. So can the ratio.
        var deviation = ratio < 1e-8 ? ratio
            : ratio < 1e8 ? Math.Sqrt(GammaFunctions.LogOnePlus(ratio * ratio))
            : double.IsFinite(ratio) ? Math.Sqrt(2.0 * Math.Log(ratio))
            : Math.Sqrt(2.0 * (Math.Log(standardDeviation) - Math.Log(mean)));

        // Use the rounded σ, so that its rounding does not change the mean.
        var half = 0.5 * deviation * deviation;
        var (difference, rest) = PreciseLogarithm.Difference(mean, half);
        return new LogNormalDistribution(
            difference + (rest - Math.FusedMultiplyAdd(0.5 * deviation, deviation, -half)), deviation);
    }

    /// <summary>
    /// Creates the distribution that puts an amount between <paramref name="lower"/> and <paramref name="upper"/> with
    /// probability <paramref name="level"/>, and leaves out the same probability on each side.
    /// </summary>
    /// <remarks>
    /// The median is √(<paramref name="lower"/> × <paramref name="upper"/>). <see cref="ContinuousDistribution.GetInterval"/>
    /// gives the range back, apart from the rounding of the parameters.
    /// </remarks>
    /// <param name="lower">The lower end of the range, which is positive.</param>
    /// <param name="upper">The upper end of the range, which is above the lower one.</param>
    /// <param name="level">The probability, such as 0.9 for a range with 5% below it and 5% above it.</param>
    /// <exception cref="ArgumentOutOfRangeException">An end is not positive and finite, <paramref name="upper"/> is not
    /// above <paramref name="lower"/>, <paramref name="level"/> is not between 0 and 1, or no
    /// <see cref="LogStandardDeviation"/> in the range of a <see cref="double"/> fits.</exception>
    public static LogNormalDistribution FromInterval(double lower, double upper, double level)
    {
        IntervalFit.Validate(lower, upper, level, 0.0, double.PositiveInfinity);

        var halfWidth = 0.5 * BetaDensity.LogRatio(lower, upper - lower, upper);
        return new LogNormalDistribution(
            (0.5 * Math.Log(lower)) + (0.5 * Math.Log(upper)),
            IntervalFit.GetScale(halfWidth, unit => new HalfNormalDistribution(unit).Quantile(level), level));
    }

    private protected override double GetDensity(double x)
    {
        if (x <= 0.0 || double.IsInfinity(x))
        {
            return 0.0;
        }

        var (z, rest) = Standardize(x);

        // Beyond this even the smallest x and σ leave nothing.
        if (!(Math.Abs(z) <= 60.0))
        {
            return 0.0;
        }

        // The density is exp(-z² / 2) / (√(2π) σ x). Any of its parts can be out of range when the result is not, so
        // this keeps their powers of two apart until the end.
        var square = z * z;
        var correction = 1.0 - (0.5 * Math.FusedMultiplyAdd(z, z, -square)) - (z * rest);
        var isSmall = square > 1400.0;
        var (exponential, power) = Split(Math.Exp((isSmall ? -0.125 : -0.5) * square));

        if (isSmall)
        {
            exponential *= exponential;
            exponential *= exponential;
            power *= 4;
        }

        var (amount, powerOfAmount) = Split(x);
        var (deviation, powerOfDeviation) = Split(LogStandardDeviation);
        return Math.ScaleB(
            exponential * correction / (NormalFunctions.SqrtTwoPi * amount * deviation),
            power - powerOfAmount - powerOfDeviation);

        static (double Fraction, int Power) Split(double value)
        {
            var power = Math.ILogB(value);
            return (Math.ScaleB(value, -power), power);
        }
    }

    private protected override double GetLogDensity(double x)
    {
        if (x <= 0.0 || double.IsInfinity(x))
        {
            return double.NegativeInfinity;
        }

        var (z, _) = Standardize(x);
        var halfSquare = Math.Abs(z) > NormalFunctions.LargeQuotient ? GetLargeHalfSquare(x) : 0.5 * z * z;
        return -halfSquare - Math.Log(x) - Math.Log(LogStandardDeviation) - NormalFunctions.LogSqrtTwoPi;
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        if (x <= 0.0)
        {
            return (0.0, whole);
        }

        if (double.IsInfinity(x))
        {
            return (whole, 0.0);
        }

        var (z, rest) = Standardize(x);
        var beyond = NormalFunctions.Tail(Math.Abs(z), z > 0.0 ? rest : -rest) * whole;
        return z > 0.0 ? (whole - beyond, beyond) : (beyond, whole - beyond);
    }

    private protected override (double Lower, double Upper) GetCentralRange(double level)
    {
        // A distance too small for a normal number keeps its digits in smaller units.
        var units = level < 1e-300 ? 1L << 60 : 1.0;
        var distance = new HalfNormalDistribution(units).Quantile(level);
        var deviation = LogStandardDeviation / units;
        return (ExpOfSum(LogMean, -distance, deviation), ExpOfSum(LogMean, distance, deviation));
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        var z = NormalFunctions.UpperQuantile(probability);
        return ExpOfSum(LogMean, upper ? z : -z, LogStandardDeviation);
    }

    private double GetLargeHalfSquare(double x)
    {
        var (difference, rest) = PreciseLogarithm.Difference(x, LogMean);
        return NormalFunctions.LargeHalfSquare(difference, rest, LogStandardDeviation);
    }

    /// <summary>
    /// Gets <c>(ln(x) - μ) / σ</c>, and what its rounding leaves out. The tails and the density magnify an error in it
    /// by up to its square, which is over a thousand.
    /// </summary>
    private (double Value, double Remainder) Standardize(double x)
    {
        var (difference, rest) = PreciseLogarithm.Difference(x, LogMean);
        var deviation = LogStandardDeviation;

        if (deviation < 1e-200)
        {
            // Bring the remainder of the division into range. A difference that then overflows is far outside anyway.
            const double TwoToThe600 = 4.149515568880993E+180;
            difference *= TwoToThe600;
            rest *= TwoToThe600;
            deviation *= TwoToThe600;
        }

        var z = difference / deviation;
        return Math.Abs(z) <= 60.0
            ? (z, (Math.FusedMultiplyAdd(-z, deviation, difference) + rest) / deviation)
            : (z, 0.0);
    }

    /// <summary>
    /// Gets <c>exp(a + b c)</c>. The exponential magnifies the rounding of a large sum, so this corrects for it.
    /// </summary>
    private static double ExpOfSum(double a, double b, double c)
    {
        // Knuth's method gives the rounding error of the sum.
        var product = b * c;
        var rounded = a + product;

        // The errors of an infinite sum are not numbers.
        if (double.IsInfinity(rounded))
        {
            return Math.Exp(rounded);
        }

        var shift = rounded - a;
        var error = (a - (rounded - shift)) + (product - shift) + Math.FusedMultiplyAdd(b, c, -product);

        // Two huge numbers that nearly cancel can leave an error above one. So add it to the sum first, and correct
        // only for what that addition loses, which is always small.
        var sum = rounded + error;
        var rest = (rounded - sum) + error;
        var value = Math.Exp(sum);
        return double.IsInfinity(value) ? value : Math.FusedMultiplyAdd(value, rest, value);
    }
}
