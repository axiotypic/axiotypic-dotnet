// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The F distribution, which the ratio of two independent estimates of the same variance follows.
/// </summary>
public sealed class FDistribution : ContinuousDistribution
{
    private readonly BetaFunction _beta;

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

        var (below, above) = GetShares(x);
        return above == 0.0 ? 0.0 : _beta.Front(below, above, x);
    }

    private protected override double GetScaledDensity(double x)
    {
        var (below, above) = GetShares(x);
        return above == 0.0 ? 0.0 : _beta.Front(below, above);
    }

    private protected override (double Lower, double Upper) GetTails(double x)
    {
        if (x <= 0.0)
        {
            return (0.0, 1.0);
        }

        var (below, above) = GetShares(x);
        return _beta.Tails(below, above);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        // Half the logarithm is close to normal, with a spread that depends on both degrees of freedom.
        var p = 1.0 / NumeratorDegreesOfFreedom;
        var q = 1.0 / DenominatorDegreesOfFreedom;
        var z = NormalFunctions.UpperQuantile(probability);
        var start = q - p + ((upper ? z : -z) * Math.Sqrt(2.0 * (p + q)));
        return SolvePositive(probability, upper, start, NumeratorDegreesOfFreedom / DenominatorDegreesOfFreedom);
    }

    /// <summary>Gets the argument of the beta function and one less it, each without cancelling.</summary>
    private (double Below, double Above) GetShares(double x)
    {
        var ratio = NumeratorDegreesOfFreedom / DenominatorDegreesOfFreedom * x;
        return double.IsInfinity(ratio) ? (1.0, 0.0) : (ratio / (1.0 + ratio), 1.0 / (1.0 + ratio));
    }
}
