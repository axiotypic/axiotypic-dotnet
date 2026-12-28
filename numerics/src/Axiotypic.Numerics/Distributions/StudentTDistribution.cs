// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Distributions;

/// <summary>
/// Student's t distribution. For a sample of n independent values from a normal population, the difference between the
/// sample's mean and the population's, over s / √n, follows it with n - 1 degrees of freedom. Here s is the sample's
/// standard deviation.
/// </summary>
/// <remarks>
/// With a location and a scale, it describes a value that is usually near the location but can be far from it. The
/// fewer the degrees of freedom, the more likely are values that are many scales away. The standard deviation is finite
/// only above two degrees of freedom and then exceeds the scale. With many degrees of freedom the distribution is close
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

    /// <summary>
    /// Creates the distribution that puts a value between <paramref name="lower"/> and <paramref name="upper"/> with
    /// probability <paramref name="level"/>, and leaves out the same probability on each side.
    /// </summary>
    /// <remarks>
    /// The location is halfway between the ends. A range alone does not say how far beyond it a value can be, so choose
    /// the degrees of freedom. <see cref="ContinuousDistribution.GetInterval"/> gives the range back, apart from the
    /// rounding of the parameters.
    /// </remarks>
    /// <param name="degreesOfFreedom">The degrees of freedom, from 0.01 to 1e15.</param>
    /// <param name="lower">The lower end of the range.</param>
    /// <param name="upper">The upper end of the range, which is above the lower one.</param>
    /// <param name="level">The probability, such as 0.9 for a range with 5% below it and 5% above it.</param>
    /// <exception cref="ArgumentOutOfRangeException">The degrees of freedom are out of range, an end is not finite,
    /// <paramref name="upper"/> is not above <paramref name="lower"/>, <paramref name="level"/> is not between 0 and 1, or
    /// no scale in the range of a <see cref="double"/> fits.</exception>
    public static StudentTDistribution FromInterval(double degreesOfFreedom, double lower, double upper, double level)
    {
        _ = ValidateDegreesOfFreedom(degreesOfFreedom, nameof(degreesOfFreedom));
        IntervalFit.Validate(lower, upper, level, double.NegativeInfinity, double.PositiveInfinity);

        var (center, halfWidth) = IntervalFit.GetCenter(lower, upper);
        var scale = IntervalFit.GetScale(
            halfWidth, unit => new HalfStudentTDistribution(degreesOfFreedom, unit).Quantile(level), level);
        return new StudentTDistribution(degreesOfFreedom, center, scale);
    }

    private protected override (double Lower, double Upper) GetCentralRange(double level)
    {
        return IntervalFit.GetRange(Location, Scale, unit => GetMagnitude(unit).Quantile(level));
    }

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

        if (double.IsInfinity(distance) && Scale < 1.0)
        {
            // With few degrees of freedom the distance for a scale of one can overflow when this one does not.
            distance = GetMagnitude(Scale).UpperQuantile(2.0 * probability);
            return upper ? Location + distance : Location - distance;
        }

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

    /// <summary>Gets the distribution of the distance from the location, for another scale.</summary>
    private HalfStudentTDistribution GetMagnitude(double scale)
    {
        return scale == 1.0 ? Magnitude : new HalfStudentTDistribution(DegreesOfFreedom, scale);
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
