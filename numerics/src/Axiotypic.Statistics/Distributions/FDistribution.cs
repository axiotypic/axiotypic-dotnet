// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The F distribution, which the ratio of the variances of two independent normal samples follows when the populations
/// have equal variances. The degrees of freedom are one less than each sample's size.
/// </summary>
/// <remarks>
/// For the formulas, see <see href="https://www.itl.nist.gov/div898/handbook/eda/section3/eda3665.htm">
/// the F distribution in the NIST/SEMATECH handbook</see>.
/// </remarks>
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

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private protected override double GetDensity(double x)
    {
        if (x <= 0.0)
        {
            return x < 0.0 || NumeratorDegreesOfFreedom > 2.0 ? 0.0
                : NumeratorDegreesOfFreedom == 2.0 ? 1.0
                : double.PositiveInfinity;
        }

        return double.IsInfinity(x) ? 0.0 : GetFront(x, 1.0, x);
    }

    private protected override double GetLogDensity(double x)
    {
        if (x <= 0.0 || double.IsInfinity(x))
        {
            // The density is zero, one or infinite here.
            return Math.Log(GetDensity(x));
        }

        var ratio = _unit * x;

        if (NumeratorDegreesOfFreedom < 8.0 && ratio < 0.1)
        {
            // Near zero the exponent below is close to a multiple of ln(x). With few degrees of freedom that multiple
            // is near one, and dividing by x cancels most of it. So collect the two first.
            var power = (0.5 * NumeratorDegreesOfFreedom) - 1.0;
            var total = 0.5 * (NumeratorDegreesOfFreedom + DenominatorDegreesOfFreedom);
            return _beta.LogScale
                + (power * Math.Log(x))
                + (total * (GammaFunctions.LogOnePlus(_unit) - GammaFunctions.LogOnePlus(ratio)));
        }

        if (IsAtEnd(ratio))
        {
            return _beta.LogScale
                + _beta.FrontExponentAtEnd(GetLogOfSmallerShare(x, ratio), isLower: ratio < 1.0)
                - Math.Log(x);
        }

        var rest = 1.0 / (1.0 + ratio);
        return _beta.LogScale + _beta.FrontExponent(ratio / (1.0 + ratio), rest, GetExcess(x, rest)) - Math.Log(x);
    }

    private protected override double GetScaledDensity(double x, double whole)
    {
        return GetFront(x, whole, 1.0);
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

        var ratio = _unit * x;

        if (IsAtEnd(ratio))
        {
            return _beta.TailsAtEnd(GetLogOfSmallerShare(x, ratio), isLower: ratio < 1.0, whole);
        }

        var rest = 1.0 / (1.0 + ratio);
        return _beta.Tails(ratio / (1.0 + ratio), rest, GetExcess(x, rest), whole);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        // With many degrees of freedom, ln(F) is approximately normal with mean q - p and variance 2(p + q).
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

    private double GetFront(double x, double factor, double divisor)
    {
        var ratio = _unit * x;

        if (IsAtEnd(ratio))
        {
            return _beta.FrontAtEnd(GetLogOfSmallerShare(x, ratio), isLower: ratio < 1.0, factor, divisor);
        }

        var rest = 1.0 / (1.0 + ratio);
        return _beta.Front(ratio / (1.0 + ratio), rest, GetExcess(x, rest), factor, divisor);
    }

    /// <summary>
    /// Gets how far the argument of the beta function is above its mean, times both shapes together. Near one the
    /// difference from <paramref name="x"/> is exact, so the probabilities rise with it but for their last digits.
    /// </summary>
    private double GetExcess(double x, double rest)
    {
        return 0.5 * NumeratorDegreesOfFreedom * rest * (x - 1.0);
    }

    /// <summary>Gets the logarithm of the ratio or its inverse, whichever is below one.</summary>
    private double GetLogOfSmallerShare(double x, double ratio)
    {
        var log = Math.Log(_unit) + Math.Log(x);
        return ratio < 1.0 ? log : -log;
    }
}
