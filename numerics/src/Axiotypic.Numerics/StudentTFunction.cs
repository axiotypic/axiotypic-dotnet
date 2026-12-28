// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>The density and the tails of a t distribution for one number of degrees of freedom.</summary>
/// <remarks>
/// An overflowing distance is given as half the distance with a factor of two. Apply that factor after dividing
/// by the scale, since halving a subnormal scale can lose digits or give zero.
/// </remarks>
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

    /// <summary>
    /// Gets the distance beyond which the two tails add up to <paramref name="probability"/> when the distance
    /// at unit scale overflows. Halving the result can keep it in range even when the scale cannot be halved.
    /// </summary>
    public double LargeDistance(double probability, double scale, bool halve)
    {
        // Invert the far tail in MagnitudeTails, (2 peak / √ν) (√ν / t)^ν. Only the scaled result needs to fit.
        var logRatio = Math.Log(2.0 * Peak / _root) - Math.Log(probability);
        return Math.Exp(Math.Log(scale) + (logRatio / _degreesOfFreedom) + Math.Log(halve ? 0.5 * _root : _root));
    }

    /// <summary>Gets the density at a nonnegative distance. A weight of two combines both sides before rounding.</summary>
    public double Density(double distance, double scale, double distanceFactor = 1.0, double weight = 1.0)
    {
        var t = distance / scale * distanceFactor;
        var peak = weight * Peak;

        if (IsFar(t))
        {
            var root = FarRoot(t, distance, scale, distanceFactor);
            // The ratio alone can overflow at a subnormal distance. Since t exceeds 1e9 times √ν,
            // scaling the distance by 2³² brings that ratio into range even for the smallest scale.
            var unit = distance < 1e-290 ? 1L << 32 : 1.0;
            return root * (_root / (distance * unit)) * (peak / distanceFactor) * (root * unit);
        }

        return GammaFunctions.ScaledExp(Exponent(t), peak, scale);
    }

    /// <summary>
    /// Gets the natural logarithm of the density at a distance from the center, which is not negative.
    /// </summary>
    public double LogDensity(double distance, double scale, double distanceFactor = 1.0)
    {
        var t = distance / scale * distanceFactor;

        return Math.Log(Peak) - Math.Log(scale) + (IsFar(t)
            ? (_degreesOfFreedom + 1.0) * LogOfInverse(distance, scale, distanceFactor)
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
            var root = FarRoot(t, distance, scale, 1.0);
            return Peak * _root * whole * root * root;
        }

        return GammaFunctions.ScaledExp(Exponent(t), t * Peak * whole, 1.0);
    }

    /// <summary>
    /// Gets the probabilities of a value within a distance of the center, and beyond it, times <paramref name="whole"/>.
    /// The distance is not negative.
    /// </summary>
    public (double Within, double Beyond) MagnitudeTails(
        double distance, double scale, double whole, double distanceFactor = 1.0)
    {
        var t = distance / scale * distanceFactor;

        if (IsFar(t))
        {
            var root = FarRoot(t, distance, scale, distanceFactor);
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
    private double FarRoot(double t, double distance, double scale, double distanceFactor)
    {
        // A tiny scale can make t overflow. With few degrees of freedom the power is then still not small.
        return double.IsFinite(t)
            ? Math.Pow(_root / t, 0.5 * _degreesOfFreedom)
            : Math.Exp(0.5 * _degreesOfFreedom * LogOfInverse(distance, scale, distanceFactor));
    }

    /// <summary>Gets <c>ln(√ν / t)</c>.</summary>
    private double LogOfInverse(double distance, double scale, double distanceFactor)
    {
        var logarithm = (0.5 * Math.Log(_degreesOfFreedom)) - (Math.Log(distance) - Math.Log(scale));
        return distanceFactor == 1.0 ? logarithm : logarithm - Math.Log(2.0);
    }
}
