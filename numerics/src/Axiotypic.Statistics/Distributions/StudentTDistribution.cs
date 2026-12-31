// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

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
/// For the formulas, see <see href="https://www.itl.nist.gov/div898/handbook/eda/section3/eda3664.htm">
/// Student's t distribution in the NIST/SEMATECH handbook</see>.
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

        var magnitude = new HalfStudentTDistribution(degreesOfFreedom, 1.0);
        var scale = IntervalFit.GetScale(lower, upper, level, magnitude);
        return new StudentTDistribution(degreesOfFreedom, IntervalFit.GetCenter(lower, upper), scale);
    }

    private protected override (double Lower, double Upper) GetCentralRange(double level)
    {
        var (distance, units) = IntervalFit.GetDistance(level, Magnitude);
        var scale = Scale / units;
        if (double.IsInfinity(distance))
        {
            (distance, scale) = GetLargeDistance(1.0 - level);
        }

        return IntervalFit.GetRange(Location, scale, distance);
    }

    private protected override double GetDensity(double x)
    {
        if (double.IsInfinity(x))
        {
            return 0.0;
        }

        var (distance, factor) = GetDistance(x);
        return _function.Density(distance, Scale, factor);
    }

    private protected override double GetLogDensity(double x)
    {
        var (distance, factor) = GetDistance(x);
        return _function.LogDensity(distance, Scale, factor);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        var (distance, factor) = GetDistance(x);
        var beyond = double.IsInfinity(x) ? 0.0 : _function.MagnitudeTails(distance, Scale, 0.5 * whole, factor).Beyond;
        return x > Location ? (whole - beyond, beyond) : (beyond, whole - beyond);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        // Near the center the probability between the value and the location keeps the digits that a tail close to a
        // half loses.
        var distance = probability > 0.25
            ? Magnitude.Quantile(1.0 - (2.0 * probability))
            : Magnitude.UpperQuantile(2.0 * probability);

        var scale = Scale;
        if (double.IsInfinity(distance))
        {
            (distance, scale) = GetLargeDistance(2.0 * probability);
        }

        // The product alone can overflow.
        return probability == 0.5 ? Location : Math.FusedMultiplyAdd(scale, upper ? distance : -distance, Location);
    }

    /// <summary>
    /// Gets how many scales from the location a value is within, with <paramref name="probability"/>. Near the center
    /// this probability keeps the digits that a tail close to a half loses.
    /// </summary>
    internal double GetCentralQuantile(double probability)
    {
        return Magnitude.Quantile(probability);
    }

    /// <summary>
    /// Gets an overflowing standard distance in units that let the location bring the quantile back into range.
    /// </summary>
    private (double Distance, double Scale) GetLargeDistance(double probability)
    {
        return (_function.LargeDistance(probability, Scale, halve: true), 2.0);
    }

    private double GetVarianceOfStandard()
    {
        return DegreesOfFreedom > 2.0 ? DegreesOfFreedom / (DegreesOfFreedom - 2.0)
            : DegreesOfFreedom > 1.0 ? double.PositiveInfinity
            : double.NaN;
    }

    /// <summary>
    /// Gets the distance from the location as a product, which can be too large for a <see cref="double"/>.
    /// </summary>
    private (double Distance, double Factor) GetDistance(double x)
    {
        var distance = Math.Abs(x - Location);

        return double.IsInfinity(distance)
            ? (Math.Abs((0.5 * x) - (0.5 * Location)), 2.0)
            : (distance, 1.0);
    }
}
