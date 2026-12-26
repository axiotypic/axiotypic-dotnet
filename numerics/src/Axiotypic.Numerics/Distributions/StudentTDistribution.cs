// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// Student's t distribution. For a sample of n independent values from a normal population, the difference between the
/// sample's mean and the population's, over s / √n, follows it with n - 1 degrees of freedom. Here s is the sample's
/// standard deviation.
/// </summary>
public sealed class StudentTDistribution : ContinuousDistribution
{
    private static readonly double s_errorOfOneHalf = GammaFunctions.StirlingError(0.5);

    private readonly BetaFunction _beta;
    private readonly double _peak;

    // Only quantiles near the center need this, and most t-tests ask for none.
    private FDistribution? _square;

    /// <summary>Initializes a t distribution from its degrees of freedom, which can be a fraction.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0.01 to 1e15.</exception>
    public StudentTDistribution(double degreesOfFreedom)
    {
        DegreesOfFreedom = ValidateDegreesOfFreedom(degreesOfFreedom, nameof(degreesOfFreedom));

        var half = 0.5 * degreesOfFreedom;
        var errorOfHalf = GammaFunctions.StirlingError(half);
        var errorOfSum = GammaFunctions.StirlingError(half + 0.5);
        _beta = new BetaFunction(half, 0.5, errorOfHalf, s_errorOfOneHalf, errorOfSum);

        // Γ((ν + 1) / 2) / (√(πν) Γ(ν / 2)), by Stirling's formula.
        _peak = Math.Exp(
                errorOfSum
                - errorOfHalf
                + (half * GammaFunctions.LogOnePlus(0.5 / half))
                - 0.5)
            / NormalFunctions.SqrtTwoPi;
    }

    /// <summary>Gets the degrees of freedom.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Gets the mean, which is zero, or NaN for one degree of freedom or fewer.</summary>
    public override double Mean => DegreesOfFreedom > 1.0 ? 0.0 : double.NaN;

    /// <summary>
    /// Gets the variance, which is infinite for two degrees of freedom or fewer, and NaN for one or fewer.
    /// </summary>
    public override double Variance => DegreesOfFreedom > 2.0 ? DegreesOfFreedom / (DegreesOfFreedom - 2.0)
        : DegreesOfFreedom > 1.0 ? double.PositiveInfinity
        : double.NaN;

    private protected override double GetDensity(double x)
    {
        if (IsFar(Math.Abs(x)))
        {
            var inverse = Math.Sqrt(DegreesOfFreedom) / Math.Abs(x);
            return _peak * inverse * Math.Pow(inverse, DegreesOfFreedom);
        }

        var ratio = x / DegreesOfFreedom * x;
        return _peak * Math.Exp(-0.5 * (DegreesOfFreedom + 1.0) * GammaFunctions.LogOnePlus(ratio));
    }

    private protected override double GetLogDensity(double x)
    {
        var t = Math.Abs(x);

        // Far from zero 1 + t² / ν rounds to t² / ν, whose logarithm does not need the square.
        var logOfSum = IsFar(t)
            ? 2.0 * (Math.Log(t) - (0.5 * Math.Log(DegreesOfFreedom)))
            : GammaFunctions.LogOnePlus(t / DegreesOfFreedom * t);

        return Math.Log(_peak) - (0.5 * (DegreesOfFreedom + 1.0) * logOfSum);
    }

    private protected override double GetScaledDensity(double x, double whole)
    {
        if (IsFar(x))
        {
            return GetFarPower(x, _peak * Math.Sqrt(DegreesOfFreedom) * whole);
        }

        var exponent = -0.5 * (DegreesOfFreedom + 1.0) * GammaFunctions.LogOnePlus(x / DegreesOfFreedom * x);
        return GammaFunctions.ScaledExp(exponent, x * _peak * whole, 1.0);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        var beyond = 0.5 * GetBothTails(Math.Abs(x), whole);
        return x > 0.0 ? (whole - beyond, beyond) : (beyond, whole - beyond);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        if (probability == 0.5)
        {
            return 0.0;
        }

        var value = probability > 0.25 ? GetCentralQuantile(1.0 - (2.0 * probability)) : GetTailQuantile(probability);
        return upper ? value : -value;
    }

    /// <summary>
    /// Gets the distance from zero that a value is within, with <paramref name="probability"/>. Near the center this
    /// probability keeps the digits that a tail close to a half loses. The square of t has an F distribution.
    /// </summary>
    internal double GetCentralQuantile(double probability)
    {
        var square = _square ??= new FDistribution(1.0, DegreesOfFreedom);
        return Math.Sqrt(square.Quantile(probability));
    }

    private double GetTailQuantile(double probability)
    {
        // This is close unless the tail is long, and then it is in the right direction.
        var start = Math.Min((0.5 - probability) / _peak, NormalFunctions.UpperQuantile(probability));
        return SolvePositive(probability, upper: true, Math.Log(start));
    }

    /// <summary>
    /// Gets whether <c>1 + t² / ν</c> rounds to <c>t² / ν</c>, so that both the density and the tail are powers of
    /// <c>t</c>. Squaring such a value could overflow.
    /// </summary>
    private bool IsFar(double t)
    {
        return t > 1e9 * Math.Sqrt(DegreesOfFreedom);
    }

    /// <summary>Gets the probability of a value further from zero than <paramref name="t"/> on either side.</summary>
    private double GetBothTails(double t, double whole)
    {
        if (IsFar(t))
        {
            return GetFarPower(t, 2.0 * _peak / Math.Sqrt(DegreesOfFreedom) * whole);
        }

        var square = t * t;
        var total = DegreesOfFreedom + square;
        var share = DegreesOfFreedom / total;
        return _beta.Tails(share, square / total, 0.5 * share * (1.0 - t) * (1.0 + t), whole).Lower;
    }

    /// <summary>
    /// Gets <c>(√ν / t)</c> to the power <c>ν</c>, times a factor. The power alone can be too small for a normal
    /// number, so this multiplies by its square root twice.
    /// </summary>
    private double GetFarPower(double t, double factor)
    {
        var root = Math.Pow(Math.Sqrt(DegreesOfFreedom) / t, 0.5 * DegreesOfFreedom);
        return factor * root * root;
    }
}
