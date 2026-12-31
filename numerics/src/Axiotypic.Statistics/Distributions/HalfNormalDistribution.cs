// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The half-normal distribution, for the size of a value that has a normal distribution around zero. It suits a spread
/// that is probably small and is not many times the scale.
/// </summary>
/// <remarks>
/// For the density, see <see href="https://docs.scipy.org/doc/scipy/reference/generated/scipy.stats.halfnorm.html">
/// halfnorm in SciPy</see>.
/// </remarks>
public sealed class HalfNormalDistribution : ContinuousDistribution
{
    // 1 - 2 / π.
    private const double VarianceOfStandard = 0.36338022763241865;

    // √(π / 2), which is one over the density at zero.
    private const double InverseOfPeak = 1.2533141373155003;

    /// <summary>Initializes a half-normal distribution from its scale.</summary>
    /// <param name="scale">The standard deviation of the normal distribution. The standard deviation of the size is
    /// smaller, about 0.6 times this.</param>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not positive and finite.</exception>
    public HalfNormalDistribution(double scale)
    {
        Scale = ValidatePositive(scale, nameof(scale));
    }

    /// <summary>Gets the standard deviation of the normal distribution.</summary>
    public double Scale { get; }

    /// <inheritdoc/>
    public override double Mean => 2.0 / NormalFunctions.SqrtTwoPi * Scale;

    /// <inheritdoc/>
    public override double Variance => Scale * VarianceOfStandard * Scale;

    /// <inheritdoc/>
    public override double StandardDeviation => Math.Sqrt(VarianceOfStandard) * Scale;

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private protected override double GetDensity(double x)
    {
        return x < 0.0 ? 0.0 : NormalFunctions.Density(x / Scale, Scale, weight: 2.0);
    }

    private protected override double GetLogDensity(double x)
    {
        if (x < 0.0)
        {
            return double.NegativeInfinity;
        }

        var z = x / Scale;
        var halfSquare = z > NormalFunctions.LargeQuotient ? NormalFunctions.LargeHalfSquare(x, 0.0, Scale) : 0.5 * z * z;
        return Math.Log(2.0) - halfSquare - Math.Log(Scale) - NormalFunctions.LogSqrtTwoPi;
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        return x <= 0.0 ? (0.0, whole) : NormalFunctions.MagnitudeTails(x / Scale, whole);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        return upper ? Scale * NormalFunctions.MagnitudeBeyond(probability)
            : probability < 1e-300 ? GetQuantileNearZero(probability, InverseOfPeak, Scale)
            : Scale * NormalFunctions.MagnitudeWithin(probability);
    }
}
