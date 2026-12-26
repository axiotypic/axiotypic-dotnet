// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// The half-t distribution, for the size of a value that has a t distribution around zero. It suits a spread that is
/// probably small but can be large. With one degree of freedom it is the half-Cauchy distribution.
/// </summary>
public sealed class HalfStudentTDistribution : ContinuousDistribution
{
    private readonly StudentTFunction _function;

    // Only quantiles of the lower half need this.
    private FDistribution? _square;

    /// <summary>
    /// Initializes a half-t distribution from its degrees of freedom, which can be a fraction, and its scale.
    /// </summary>
    /// <param name="degreesOfFreedom">The degrees of freedom. The fewer there are, the more likely are values that are
    /// many times the scale.</param>
    /// <param name="scale">The scale of the t distribution. It is not the standard deviation.</param>
    /// <exception cref="ArgumentOutOfRangeException">The degrees of freedom are outside 0.01 to 1e15, or the scale is not
    /// positive and finite.</exception>
    public HalfStudentTDistribution(double degreesOfFreedom, double scale)
    {
        DegreesOfFreedom = ValidateDegreesOfFreedom(degreesOfFreedom, nameof(degreesOfFreedom));
        Scale = ValidatePositive(scale, nameof(scale));
        _function = new StudentTFunction(degreesOfFreedom);
    }

    /// <summary>Gets the degrees of freedom.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Gets the scale of the t distribution. It is not the standard deviation.</summary>
    public double Scale { get; }

    /// <summary>Gets the mean, or NaN for one degree of freedom or fewer.</summary>
    public override double Mean => GetMeanOfStandard() * Scale;

    /// <summary>
    /// Gets the variance, which is infinite for two degrees of freedom or fewer, and NaN for one or fewer.
    /// </summary>
    public override double Variance => Scale * GetVarianceOfStandard() * Scale;

    /// <summary>
    /// Gets the standard deviation, which is infinite for two degrees of freedom or fewer, and NaN for one or fewer.
    /// </summary>
    public override double StandardDeviation => Math.Sqrt(GetVarianceOfStandard()) * Scale;

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private protected override double GetDensity(double x)
    {
        return x < 0.0 || double.IsInfinity(x) ? 0.0 : 2.0 * _function.Density(x, Scale);
    }

    private protected override double GetLogDensity(double x)
    {
        return Math.Log(2.0) + _function.LogDensity(x, Scale);
    }

    private protected override double GetScaledDensity(double x, double whole)
    {
        return 2.0 * _function.ScaledDensity(x, Scale, whole);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        return x <= 0.0 ? (0.0, whole)
            : double.IsInfinity(x) ? (whole, 0.0)
            : _function.MagnitudeTails(x, Scale, whole);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        if (upper)
        {
            // This is close unless the tail is long, and then it is in the right direction.
            var start = Math.Min(
                (1.0 - probability) / (2.0 * _function.Peak), NormalFunctions.MagnitudeBeyond(probability));
            return SolvePositive(probability, upper: true, Math.Log(start) + Math.Log(Scale));
        }

        // The density is flat this close to zero, and the square could be too small for a double.
        if (probability < 1e-10)
        {
            return probability / (2.0 * _function.Peak) * Scale;
        }

        // The square of t has an F distribution.
        var square = _square ??= new FDistribution(1.0, DegreesOfFreedom);
        return Math.Sqrt(square.Quantile(probability)) * Scale;
    }

    private double GetMeanOfStandard()
    {
        return DegreesOfFreedom > 1.0
            ? 2.0 * _function.Peak * (DegreesOfFreedom / (DegreesOfFreedom - 1.0))
            : double.NaN;
    }

    private double GetVarianceOfStandard()
    {
        var mean = GetMeanOfStandard();

        return DegreesOfFreedom > 2.0 ? (DegreesOfFreedom / (DegreesOfFreedom - 2.0)) - (mean * mean)
            : DegreesOfFreedom > 1.0 ? double.PositiveInfinity
            : double.NaN;
    }
}
