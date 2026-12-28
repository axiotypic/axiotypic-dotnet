// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>The density and the tails of a t distribution for one number of degrees of freedom.</summary>
internal readonly struct StudentTFunction
{
    private static readonly double s_errorOfOneHalf = GammaFunctions.StirlingError(0.5);

    private readonly double _degreesOfFreedom;
    private readonly double _root;
    private readonly BetaFunction _beta;

    public StudentTFunction(double degreesOfFreedom)
    {
        _degreesOfFreedom = degreesOfFreedom;
        _root = Math.Sqrt(degreesOfFreedom);

        var half = 0.5 * degreesOfFreedom;
        var errorOfHalf = GammaFunctions.StirlingError(half);
        var errorOfSum = GammaFunctions.StirlingError(half + 0.5);
        _beta = new BetaFunction(half, 0.5, errorOfHalf, s_errorOfOneHalf, errorOfSum);

        // Γ((ν + 1) / 2) / (√(πν) Γ(ν / 2)), by Stirling's formula.
        Peak = Math.Exp(
                errorOfSum
                - errorOfHalf
                + (half * GammaFunctions.LogOnePlus(0.5 / half))
                - 0.5)
            / NormalFunctions.SqrtTwoPi;
    }

    /// <summary>Gets the density at the center for a scale of one.</summary>
    public double Peak { get; }

    /// <summary>Gets the density at a distance from the center, which is not negative.</summary>
    public double Density(double distance, double scale)
    {
        var t = distance / scale;

        if (IsFar(t))
        {
            var root = FarRoot(distance, scale);
            // The ratio alone can overflow at a subnormal distance. Since t exceeds 1e9 times √ν,
            // scaling the distance by 2³² brings that ratio into range even for the smallest scale.
            var unit = distance < 1e-290 ? 1L << 32 : 1.0;
            return root * (_root / (distance * unit)) * Peak * (root * unit);
        }

        return GammaFunctions.ScaledExp(Exponent(t), Peak, scale);
    }

    /// <summary>
    /// Gets the natural logarithm of the density at a distance from the center, which is not negative.
    /// </summary>
    public double LogDensity(double distance, double scale)
    {
        var t = distance / scale;

        return Math.Log(Peak) - Math.Log(scale) + (IsFar(t)
            ? (_degreesOfFreedom + 1.0) * LogOfInverse(distance, scale)
            : Exponent(t));
    }

    /// <summary>
    /// Gets a distance from the center, which is not negative, times its density, times <paramref name="whole"/>.
    /// </summary>
    public double ScaledDensity(double distance, double scale, double whole)
    {
        var t = distance / scale;

        if (IsFar(t))
        {
            var root = FarRoot(distance, scale);
            return Peak * _root * whole * root * root;
        }

        return GammaFunctions.ScaledExp(Exponent(t), t * Peak * whole, 1.0);
    }

    /// <summary>
    /// Gets the probabilities of a value within a distance of the center, and beyond it, times <paramref name="whole"/>.
    /// The distance is not negative.
    /// </summary>
    public (double Within, double Beyond) MagnitudeTails(double distance, double scale, double whole)
    {
        var t = distance / scale;

        if (IsFar(t))
        {
            var root = FarRoot(distance, scale);
            var beyond = 2.0 * Peak / _root * whole * root * root;
            return (whole - beyond, beyond);
        }

        // The density is flat this close to zero, and the square could be too small for a double.
        if (t < 1e-9 * Math.Min(1.0, _root))
        {
            var within = 2.0 * Peak * t * whole;
            return (within, whole - within);
        }

        var square = t * t;
        var total = _degreesOfFreedom + square;
        var share = _degreesOfFreedom / total;
        var tails = _beta.Tails(share, square / total, 0.5 * share * (1.0 - t) * (1.0 + t), whole);
        return (tails.Upper, tails.Lower);
    }

    /// <summary>
    /// Gets whether <c>1 + t² / ν</c> rounds to <c>t² / ν</c>, so that both the density and the tail are powers of
    /// <c>t</c>. Squaring such a value could overflow.
    /// </summary>
    private bool IsFar(double t)
    {
        return t > 1e9 * _root;
    }

    private double Exponent(double t)
    {
        return -0.5 * (_degreesOfFreedom + 1.0) * GammaFunctions.LogOnePlus(t / _degreesOfFreedom * t);
    }

    /// <summary>
    /// Gets the square root of <c>√ν / t</c> to the power <c>ν</c>. The power alone can be too small for a normal
    /// number, so the caller multiplies by its square root twice.
    /// </summary>
    private double FarRoot(double distance, double scale)
    {
        var t = distance / scale;

        // A tiny scale can make t overflow. With few degrees of freedom the power is then still not small.
        return double.IsFinite(t)
            ? Math.Pow(_root / t, 0.5 * _degreesOfFreedom)
            : Math.Exp(0.5 * _degreesOfFreedom * LogOfInverse(distance, scale));
    }

    /// <summary>Gets <c>ln(√ν / t)</c>.</summary>
    private double LogOfInverse(double distance, double scale)
    {
        return (0.5 * Math.Log(_degreesOfFreedom)) - (Math.Log(distance) - Math.Log(scale));
    }
}
