// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// The half-normal distribution, for the size of a value that has a normal distribution around zero. It suits a spread
/// that is probably small and is not many times the scale.
/// </summary>
public sealed class HalfNormalDistribution : ContinuousDistribution
{
    // 1 - 2 / π.
    private const double VarianceOfStandard = 0.36338022763241865;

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
        return x < 0.0 ? 0.0 : 2.0 * NormalFunctions.Density(x / Scale, Scale);
    }

    private protected override double GetLogDensity(double x)
    {
        // Halve first, because the square can overflow when half of it does not.
        var z = x / Scale;
        return Math.Log(2.0) - NormalFunctions.LogSqrtTwoPi - (0.5 * z * z) - Math.Log(Scale);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        return x <= 0.0 ? (0.0, whole) : NormalFunctions.MagnitudeTails(x / Scale, whole);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        return Scale * (upper
            ? NormalFunctions.MagnitudeBeyond(probability)
            : NormalFunctions.MagnitudeWithin(probability));
    }
}
