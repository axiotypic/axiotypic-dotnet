// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// The chi-squared distribution, which the sum of the squares of independent standard normal values follows.
/// </summary>
public sealed class ChiSquaredDistribution : ContinuousDistribution
{
    private readonly double _shape;
    private readonly double _stirlingError;

    /// <summary>Initializes a chi-squared distribution from its degrees of freedom, which can be a fraction.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0.01 to 1e15.</exception>
    public ChiSquaredDistribution(double degreesOfFreedom)
    {
        DegreesOfFreedom = ValidateDegreesOfFreedom(degreesOfFreedom, nameof(degreesOfFreedom));
        _shape = 0.5 * degreesOfFreedom;
        _stirlingError = GammaFunctions.StirlingError(_shape);
    }

    /// <summary>Gets the degrees of freedom.</summary>
    public double DegreesOfFreedom { get; }

    /// <inheritdoc/>
    public override double Mean => DegreesOfFreedom;

    /// <inheritdoc/>
    public override double Variance => 2.0 * DegreesOfFreedom;

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private protected override double GetDensity(double x)
    {
        if (x <= 0.0)
        {
            return x < 0.0 || _shape > 1.0 ? 0.0 : _shape == 1.0 ? 0.5 : double.PositiveInfinity;
        }

        return double.IsInfinity(x) ? 0.0 : GammaFunctions.Front(DegreesOfFreedom, x, _stirlingError, _shape, x);
    }

    private protected override double GetLogDensity(double x)
    {
        if (x == 0.0)
        {
            return Math.Log(GetDensity(x));
        }

        return GammaFunctions.LogFront(DegreesOfFreedom, x, _stirlingError) + Math.Log(_shape) - Math.Log(x);
    }

    private protected override double GetScaledDensity(double x, double whole)
    {
        return GammaFunctions.Front(DegreesOfFreedom, x, _stirlingError, _shape * whole);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        return x <= 0.0 ? (0.0, whole)
            : double.IsInfinity(x) ? (whole, 0.0)
            : GammaFunctions.Tails(DegreesOfFreedom, x, _stirlingError, whole);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        return SolvePositive(probability, upper,
            GammaFunctions.EstimateLogQuantile(DegreesOfFreedom, _stirlingError, probability, upper));
    }
}
