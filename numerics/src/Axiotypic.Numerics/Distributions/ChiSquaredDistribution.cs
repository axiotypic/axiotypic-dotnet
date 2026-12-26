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
        if (x <= 0.0 || double.IsInfinity(x))
        {
            // The density is zero, a half or infinite here.
            return Math.Log(GetDensity(x));
        }

        const double LogTwo = 0.69314718055994531;

        if (_shape <= 1.0)
        {
            // Halving the smallest x would round it.
            return ((_shape - 1.0) * Math.Log(x)) - (0.5 * x) - (_shape * LogTwo) - GammaFunctions.LogGamma(_shape);
        }

        // With a shape a and s = a - 1, this is (x / 2)ˢ exp(-x / 2) / (2 Γ(a)). For a large shape the logarithms of
        // those parts are large and nearly cancel. So start from the peak at x = 2s, whose logarithm comes from
        // Stirling's formula for Γ(a), and take off how far x is from it. The subtractions of one and two are exact.
        var s = _shape - 1.0;
        var logPeak = 1.0
            - (s * GammaFunctions.LogOnePlus(1.0 / s))
            - (0.5 * Math.Log(_shape))
            - _stirlingError
            - NormalFunctions.LogSqrtTwoPi
            - LogTwo;

        return logPeak - GammaFunctions.HalfScaledDeviance(x, DegreesOfFreedom - 2.0);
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
        // Wilson and Hilferty's cube of a normal value is close unless it is near or below zero.
        var z = NormalFunctions.UpperQuantile(probability);
        var spread = 2.0 / (9.0 * DegreesOfFreedom);
        var root = 1.0 - spread + ((upper ? z : -z) * Math.Sqrt(spread));

        var start = root > 0.3 ? Math.Log(DegreesOfFreedom) + (3.0 * Math.Log(root))
            : upper ? 0.0
            : LogOfSmallValue();

        return SolvePositive(probability, upper, start);

        double LogOfSmallValue()
        {
            // Near zero the lower tail is (x / 2)ᵃ / Γ(a + 1), and ln Γ(a + 1) comes from Stirling's formula.
            var logGamma = (_shape * (Math.Log(_shape) - 1.0))
                + Math.Log(NormalFunctions.SqrtTwoPi * Math.Sqrt(_shape))
                + _stirlingError;

            return ((Math.Log(probability) + logGamma) / _shape) + Math.Log(2.0);
        }
    }
}
