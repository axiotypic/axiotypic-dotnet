// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Student's t distribution. For a sample of n independent values from a normal population, the difference between the
/// sample's mean and the population's, over s / √n, follows it with n - 1 degrees of freedom. Here s is the sample's
/// standard deviation.
/// </summary>
/// <remarks>
/// With a location and a scale, it describes a value that is usually near the location but can be far from it. The
/// fewer the degrees of freedom, the more likely are values that are many scales away. The scale is not the standard
/// deviation, which is larger. With many degrees of freedom the two are nearly the same, and the distribution is close
/// to a normal one.
/// </remarks>
public sealed class StudentTDistribution : ContinuousDistribution
{
    private readonly StudentTFunction _function;

    // Only quantiles need this, and most t-tests ask for none.
    private HalfStudentTDistribution? _magnitude;

    /// <summary>
    /// Initializes a t distribution with a location of zero and a scale of one from its degrees of freedom, which can be a
    /// fraction.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0.01 to 1e15.</exception>
    public StudentTDistribution(double degreesOfFreedom)
        : this(degreesOfFreedom, 0.0, 1.0)
    {
    }

    /// <summary>
    /// Initializes a t distribution from its degrees of freedom, which can be a fraction, its location and its scale.
    /// </summary>
    /// <param name="degreesOfFreedom">The degrees of freedom.</param>
    /// <param name="location">The center, which is also the median.</param>
    /// <param name="scale">The unit of the distance from the center. It is not the standard deviation.</param>
    /// <exception cref="ArgumentOutOfRangeException">The degrees of freedom are outside 0.01 to 1e15, the location is not
    /// finite, or the scale is not positive and finite.</exception>
    public StudentTDistribution(double degreesOfFreedom, double location, double scale)
    {
        DegreesOfFreedom = ValidateDegreesOfFreedom(degreesOfFreedom, nameof(degreesOfFreedom));

        if (!double.IsFinite(location))
        {
            throw new ArgumentOutOfRangeException(nameof(location), location, "The value must be finite.");
        }

        Location = location;
        Scale = ValidatePositive(scale, nameof(scale));
        _function = new StudentTFunction(degreesOfFreedom);
    }

    /// <summary>Gets the degrees of freedom.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Gets the center, which is also the median.</summary>
    public double Location { get; }

    /// <summary>Gets the unit of the distance from the center. It is not the standard deviation.</summary>
    public double Scale { get; }

    /// <summary>Gets the mean, which is the location, or NaN for one degree of freedom or fewer.</summary>
    public override double Mean => DegreesOfFreedom > 1.0 ? Location : double.NaN;

    /// <summary>
    /// Gets the variance, which is infinite for two degrees of freedom or fewer, and NaN for one or fewer.
    /// </summary>
    public override double Variance => Scale * GetVarianceOfStandard() * Scale;

    /// <summary>
    /// Gets the standard deviation, which is infinite for two degrees of freedom or fewer, and NaN for one or fewer.
    /// </summary>
    public override double StandardDeviation => Math.Sqrt(GetVarianceOfStandard()) * Scale;

    /// <inheritdoc/>
    public override double Minimum => double.NegativeInfinity;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private HalfStudentTDistribution Magnitude => _magnitude ??= new HalfStudentTDistribution(DegreesOfFreedom, 1.0);

    private protected override double GetDensity(double x)
    {
        if (double.IsInfinity(x))
        {
            return 0.0;
        }

        var (distance, scale) = GetDistance(x);
        return _function.Density(distance, scale) * (scale / Scale);
    }

    private protected override double GetLogDensity(double x)
    {
        var (distance, scale) = GetDistance(x);
        return _function.LogDensity(distance, scale) + Math.Log(scale / Scale);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        var (distance, scale) = GetDistance(x);
        var beyond = 0.5 * (double.IsInfinity(x) ? 0.0 : _function.MagnitudeTails(distance, scale, whole).Beyond);
        return x > Location ? (whole - beyond, beyond) : (beyond, whole - beyond);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        // Near the center the probability between the value and the location keeps the digits that a tail close to a
        // half loses.
        var distance = probability > 0.25
            ? Magnitude.Quantile(1.0 - (2.0 * probability))
            : Magnitude.UpperQuantile(2.0 * probability);

        // The product alone can overflow.
        return probability == 0.5 ? Location : Math.FusedMultiplyAdd(Scale, upper ? distance : -distance, Location);
    }

    /// <summary>
    /// Gets how many scales from the location a value is within, with <paramref name="probability"/>. Near the center
    /// this probability keeps the digits that a tail close to a half loses.
    /// </summary>
    internal double GetCentralQuantile(double probability)
    {
        return Magnitude.Quantile(probability);
    }

    private double GetVarianceOfStandard()
    {
        return DegreesOfFreedom > 2.0 ? DegreesOfFreedom / (DegreesOfFreedom - 2.0)
            : DegreesOfFreedom > 1.0 ? double.PositiveInfinity
            : double.NaN;
    }

    /// <summary>
    /// Gets the distance of a finite value from the location, and the scale. If the distance does not fit in a
    /// <see cref="double"/>, this gives half of both.
    /// </summary>
    private (double Distance, double Scale) GetDistance(double x)
    {
        var distance = Math.Abs(x - Location);

        // Half of the smallest scale would round to zero.
        return double.IsInfinity(distance)
            ? (Math.Abs((0.5 * x) - (0.5 * Location)), Math.Max(0.5 * Scale, double.Epsilon))
            : (distance, Scale);
    }
}
