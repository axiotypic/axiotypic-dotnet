// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Student's t distribution, which the mean of a normal sample follows when the standard deviation is estimated from
/// the same sample.
/// </summary>
public sealed class StudentTDistribution : ContinuousDistribution
{
    private readonly BetaFunction _beta;
    private readonly double _peak;

    /// <summary>Initializes a t distribution from its degrees of freedom, which can be a fraction.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0.01 to 1e15.</exception>
    public StudentTDistribution(double degreesOfFreedom)
    {
        DegreesOfFreedom = ValidateDegreesOfFreedom(degreesOfFreedom, nameof(degreesOfFreedom));
        _beta = new BetaFunction(0.5 * degreesOfFreedom, 0.5);

        // Γ((ν + 1) / 2) / (√(πν) Γ(ν / 2)), by Stirling's formula.
        var half = 0.5 * degreesOfFreedom;
        _peak = Math.Exp(
                GammaFunctions.StirlingError(half + 0.5)
                - GammaFunctions.StirlingError(half)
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

    private protected override double GetScaledDensity(double x)
    {
        var root = Math.Sqrt(DegreesOfFreedom);
        return IsFar(x) ? _peak * root * Math.Pow(root / x, DegreesOfFreedom) : x * GetDensity(x);
    }

    private protected override (double Lower, double Upper) GetTails(double x)
    {
        var beyond = 0.5 * GetBothTails(Math.Abs(x));
        return x > 0.0 ? (1.0 - beyond, beyond) : (beyond, 1.0 - beyond);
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
    /// Gets the distance from zero that a value is within, with <paramref name="probability"/>. Near the centre this
    /// probability keeps the digits that a tail close to a half loses. The square of t has an F distribution.
    /// </summary>
    private double GetCentralQuantile(double probability)
    {
        return Math.Sqrt(new FDistribution(1.0, DegreesOfFreedom).Quantile(probability));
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
    private double GetBothTails(double t)
    {
        if (IsFar(t))
        {
            var root = Math.Sqrt(DegreesOfFreedom);
            return 2.0 * _peak / root * Math.Pow(root / t, DegreesOfFreedom);
        }

        var square = t * t;
        var total = DegreesOfFreedom + square;
        return _beta.Tails(DegreesOfFreedom / total, square / total).Lower;
    }
}
