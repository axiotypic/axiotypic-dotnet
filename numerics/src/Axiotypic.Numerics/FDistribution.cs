// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The F distribution, which the ratio of two independent estimates of the same variance follows.
/// </summary>
public sealed class FDistribution : ContinuousDistribution
{
    private readonly BetaFunction _beta;
    private readonly double _unit;

    /// <summary>
    /// Initializes an F distribution from the degrees of freedom of its numerator and its denominator, which can be
    /// fractions.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside 0.01 to 1e15.</exception>
    public FDistribution(double numeratorDegreesOfFreedom, double denominatorDegreesOfFreedom)
    {
        NumeratorDegreesOfFreedom =
            ValidateDegreesOfFreedom(numeratorDegreesOfFreedom, nameof(numeratorDegreesOfFreedom));
        DenominatorDegreesOfFreedom =
            ValidateDegreesOfFreedom(denominatorDegreesOfFreedom, nameof(denominatorDegreesOfFreedom));
        _unit = numeratorDegreesOfFreedom / denominatorDegreesOfFreedom;
        _beta = new BetaFunction(0.5 * numeratorDegreesOfFreedom, 0.5 * denominatorDegreesOfFreedom);
    }

    /// <summary>Gets the degrees of freedom of the numerator.</summary>
    public double NumeratorDegreesOfFreedom { get; }

    /// <summary>Gets the degrees of freedom of the denominator.</summary>
    public double DenominatorDegreesOfFreedom { get; }

    /// <summary>Gets the mean, or NaN for two degrees of freedom or fewer in the denominator.</summary>
    public override double Mean => DenominatorDegreesOfFreedom > 2.0
        ? DenominatorDegreesOfFreedom / (DenominatorDegreesOfFreedom - 2.0)
        : double.NaN;

    /// <summary>
    /// Gets the variance, which is infinite for four degrees of freedom or fewer in the denominator, and NaN for two
    /// or fewer.
    /// </summary>
    public override double Variance
    {
        get
        {
            var d1 = NumeratorDegreesOfFreedom;
            var d2 = DenominatorDegreesOfFreedom;

            return d2 > 4.0 ? 2.0 * Mean * Mean * (((d1 + d2 - 2.0) / d1) / (d2 - 4.0))
                : d2 > 2.0 ? double.PositiveInfinity
                : double.NaN;
        }
    }

    private protected override double GetDensity(double x)
    {
        if (x <= 0.0)
        {
            return x < 0.0 || NumeratorDegreesOfFreedom > 2.0 ? 0.0
                : NumeratorDegreesOfFreedom == 2.0 ? 1.0
                : double.PositiveInfinity;
        }

        return double.IsInfinity(x) ? 0.0 : GetFront(x, x);
    }

    private protected override double GetScaledDensity(double x)
    {
        return GetFront(x, 1.0);
    }

    private protected override (double Lower, double Upper) GetTails(double x)
    {
        if (x <= 0.0)
        {
            return (0.0, 1.0);
        }

        if (double.IsInfinity(x))
        {
            return (1.0, 0.0);
        }

        var ratio = _unit * x;

        return IsAtEnd(ratio)
            ? _beta.TailsAtEnd(GetLogOfSmallerShare(x, ratio), isLower: ratio < 1.0)
            : _beta.Tails(ratio / (1.0 + ratio), 1.0 / (1.0 + ratio));
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        // Half the logarithm is close to normal, with a spread that depends on both degrees of freedom.
        var p = 1.0 / NumeratorDegreesOfFreedom;
        var q = 1.0 / DenominatorDegreesOfFreedom;
        var z = NormalFunctions.UpperQuantile(probability);
        var start = q - p + ((upper ? z : -z) * Math.Sqrt(2.0 * (p + q)));
        return SolvePositive(probability, upper, start);
    }

    /// <summary>
    /// Gets whether the argument of the beta function is so near 0 or 1 that the ratio, or its inverse, could be out
    /// of range.
    /// </summary>
    private static bool IsAtEnd(double ratio)
    {
        return ratio is < 1e-290 or > 1e290;
    }

    private double GetFront(double x, double divisor)
    {
        var ratio = _unit * x;

        return IsAtEnd(ratio)
            ? _beta.FrontAtEnd(GetLogOfSmallerShare(x, ratio), isLower: ratio < 1.0, divisor)
            : _beta.Front(ratio / (1.0 + ratio), 1.0 / (1.0 + ratio), divisor);
    }

    /// <summary>Gets the logarithm of the ratio or its inverse, whichever is below one.</summary>
    private double GetLogOfSmallerShare(double x, double ratio)
    {
        var log = Math.Log(_unit) + Math.Log(x);
        return ratio < 1.0 ? log : -log;
    }
}
