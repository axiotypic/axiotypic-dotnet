// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The two-parameter Weibull distribution, for a lifetime or waiting time whose failure rate can change with age.
/// </summary>
/// <remarks>
/// For shape k and scale s, the probability of surviving past x is exp(−(x/s)^k) for x ≥ 0. The failure rate falls
/// for k below 1 and rises for k above 1. At k = 1 this is the exponential distribution with rate 1/s.
/// The density at zero is infinite for k below 1, 1/s for k equal to 1 and zero for k above 1.
/// In SciPy use <c>stats.weibull_min(c=k, loc=0, scale=s)</c>.
/// </remarks>
public sealed class WeibullDistribution : ContinuousDistribution
{
    /// <summary>Initializes a Weibull distribution from its shape and scale.</summary>
    /// <param name="shape">The shape, which determines how the failure rate changes with age.</param>
    /// <param name="scale">The time at which the probability of survival is exp(−1).</param>
    /// <exception cref="ArgumentOutOfRangeException">Either parameter is not positive and finite.</exception>
    public WeibullDistribution(double shape, double scale)
    {
        Shape = ValidatePositive(shape, nameof(shape));
        Scale = ValidatePositive(scale, nameof(scale));
    }

    /// <summary>Gets the shape.</summary>
    public double Shape { get; }

    /// <summary>Gets the scale, in the same units as the lifetime.</summary>
    public double Scale { get; }

    /// <summary>Gets the mean s Γ(1 + 1/k), or positive infinity if it is too large for a double.</summary>
    public override double Mean => Shape == 1.0 ? Scale : ScaleExponential(LogMoment(1));

    /// <summary>Gets the variance s² (Γ(1 + 2/k) − Γ(1 + 1/k)²).</summary>
    public override double Variance
    {
        get
        {
            var deviation = StandardDeviation;
            return deviation * deviation;
        }
    }

    /// <summary>
    /// Gets the standard deviation, which can be finite and positive even if the variance overflows or rounds to zero.
    /// </summary>
    public override double StandardDeviation
    {
        get
        {
            if (Shape == 1.0)
            {
                return Scale;
            }

            if (Shape >= 16.0)
            {
                return Scale * (Math.Sqrt(ScaledVariance(1.0 / Shape)) / Shape);
            }

            // Factor out the second moment. It can overflow even when its square root is in range.
            var second = LogMoment(2);
            if (double.IsPositiveInfinity(second))
            {
                return double.PositiveInfinity;
            }

            var fraction = -GammaFunctions.ExpMinusOne((2.0 * LogMoment(1)) - second);
            return ScaleExponential(0.5 * (second + Math.Log(fraction)));
        }
    }

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private protected override double GetDensity(double x)
    {
        return Shape == 1.0 && x >= 0.0
            ? GammaFunctions.ScaledExp(-x / Scale, 1.0, Scale)
            : Math.Exp(GetLogDensity(x));
    }

    private protected override double GetLogDensity(double x)
    {
        if (x < 0.0 || double.IsPositiveInfinity(x))
        {
            return double.NegativeInfinity;
        }

        if (Shape == 1.0)
        {
            return -Math.Log(Scale) - (x / Scale);
        }

        if (x == 0.0)
        {
            return Shape < 1.0 ? double.PositiveInfinity : double.NegativeInfinity;
        }

        // With t = (x/s)^k the density is (k/x) t exp(−t). Either factor can be out of range on its own.
        var logPower = LogPower(x);
        var power = Math.Exp(logPower);
        return double.IsPositiveInfinity(power)
            ? double.NegativeInfinity
            : BetaDensity.LogRatio(x, Shape - x, Shape) + logPower - power;
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        if (x <= 0.0)
        {
            return (0.0, whole);
        }

        var power = Shape == 1.0 ? x / Scale : Math.Exp(LogPower(x));
        if (power < 1.0)
        {
            var lower = GammaFunctions.OneMinusExpNegative(power) * whole;
            return (lower, whole - lower);
        }

        var upper = GammaFunctions.ScaledExp(-power, whole, 1.0);
        return (whole - upper, upper);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        var power = upper ? -Math.Log(probability) : -GammaFunctions.LogOnePlus(-probability);
        if (Shape == 1.0)
        {
            return Scale * power;
        }

        // Near exp(−1), −ln(p) can round to one. A small shape magnifies the lost difference.
        var logPower = upper && probability >= 0.25 && Shape < 1.0
            ? GammaFunctions.LogOnePlus(-PreciseLogarithm.Difference(probability, -1.0).High)
            : Math.Log(power);
        return ScaleExponential(logPower / Shape);
    }

    // Use x − s near the scale. Rounding x/s before raising it to a large power can change an entire tail.
    private double LogPower(double x) => Shape * BetaDensity.LogRatio(Scale, x - Scale, x);

    private double ScaleExponential(double exponent)
    {
        // Near the scale, round the change in the lifetime only after adding it to the scale.
        if (Math.Abs(exponent) < 0.5)
        {
            return Math.FusedMultiplyAdd(Scale, GammaFunctions.ExpMinusOne(exponent), Scale);
        }

        // A small or large scale can bring the exponential back into range.
        return Math.Abs(exponent) < 700.0 ? Scale * Math.Exp(exponent) : Math.Exp(Math.Log(Scale) + exponent);
    }

    // The moment at unit scale is Γ(1 + order/k). A tiny shape can overflow the argument itself.
    private double LogMoment(int order)
    {
        var argument = 1.0 + (order / Shape);
        return double.IsPositiveInfinity(argument) ? double.PositiveInfinity : GammaFunctions.LogGamma(argument);
    }

    private static double ScaledVariance(double z)
    {
        // For z = 1/k, expand (Γ(1 + 2z) − Γ(1 + z)²) / z² before either gamma rounds to one.
        // With a[n] the coefficients of Γ(1 − z) from https://dlmf.nist.gov/5.7.E3, the coefficient of
        // (−z)^(n−2) is 2^n a[n] − sum(a[j] a[n−j], j=0..n). At z = 1/16 the first omitted term is below 3e-17.
        ReadOnlySpan<double> coefficients =
        [
            1.6449340668482264, 4.303077228549151, 11.718339177218882, 26.53141916464012, 57.676112859609745,
            120.6254077476928, 247.65840041981136, 502.649810616349, 1013.6553090068471, 2036.6542815160842,
            4083.6549298829505, 8178.65476684538, 16369.654755395653, 32752.65467280418, 65519.654613867395,
            131054.65456242379, 262125.65452425514, 524268.6544960786, 1048555.6544760037,
        ];

        var result = coefficients[^1];
        for (var i = coefficients.Length - 2; i >= 0; i--)
        {
            result = coefficients[i] - (z * result);
        }

        return result;
    }
}
