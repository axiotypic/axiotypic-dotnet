// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The log-normal distribution, for an amount that is always positive and whose natural logarithm follows a normal
/// distribution. It leans to the right: a value far above the median is more likely than one as far below it.
/// </summary>
/// <remarks>
/// Both parameters describe the logarithm of the amount and not the amount itself. With <see cref="LogMean"/> μ and
/// <see cref="LogStandardDeviation"/> σ, the median of the amount is exp(μ), its mean is exp(μ + σ² / 2) and its
/// variance is (exp(σ²) - 1) exp(2μ + σ²).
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
            // This is exp(μ + σ²) √(1 - exp(-σ²)). The exponential alone can overflow, so multiply by its root twice.
            // The hyperbolic tangent of σ² / 2 keeps the digits that the subtraction loses for a small σ.
            var root = ExpOfSum(0.5 * LogMean, 0.5 * LogStandardDeviation, LogStandardDeviation);
            var square = LogStandardDeviation * LogStandardDeviation;

            var share = LogStandardDeviation < 1e-8
                ? LogStandardDeviation
                : Math.Sqrt(Math.Tanh(0.5 * square) * (1.0 + Math.Exp(-square)));

            return root * share * root;
        }
    }

    private protected override double GetDensity(double x)
    {
        if (x <= 0.0 || double.IsInfinity(x))
        {
            return 0.0;
        }

        // The density of the logarithm over x. Dividing by the root of x twice keeps each step in range.
        var root = Math.Sqrt(x);
        return NormalFunctions.Density(Standardize(x), LogStandardDeviation * root, 1.0 / root);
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

        var z = Standardize(x);
        var beyond = NormalFunctions.Tail(Math.Abs(z)) * whole;
        return z > 0.0 ? (whole - beyond, beyond) : (beyond, whole - beyond);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        var z = NormalFunctions.UpperQuantile(probability);
        return ExpOfSum(LogMean, upper ? z : -z, LogStandardDeviation);
    }

    /// <summary>
    /// Gets <c>(ln(x) - μ) / σ</c>. The logarithm of a large or small value rounds by more than the value does, and a
    /// small σ magnifies that. So this subtracts μ from the part of the logarithm that comes from the power of two in
    /// <paramref name="x"/>, which is exact, before it adds the rest.
    /// </summary>
    private double Standardize(double x)
    {
        // The first part of ln(2) has 33 bits, so its product with any exponent is exact.
        const double LogTwoHigh = 0.693147180369123816490;
        const double LogTwoLow = 1.90821492927058770002e-10;
        const double SqrtTwo = 1.4142135623730951;

        var exponent = Math.ILogB(x);
        var fraction = Math.ScaleB(x, -exponent);

        if (fraction > SqrtTwo)
        {
            fraction *= 0.5;
            exponent++;
        }

        // The rest is at most about 0.35, so a difference that it nearly cancels is between two close numbers. Those
        // subtract without rounding.
        var difference = (exponent * LogTwoHigh) - LogMean;
        var rest = (exponent * LogTwoLow) + Math.Log(fraction);
        return (difference + rest) / LogStandardDeviation;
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
