// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The exponential distribution, for the time until the next event if events come at a constant average rate and
/// independently. It is the gamma distribution with a shape of one.
/// </summary>
/// <remarks>
/// Keep time and rate in matching units. At three arrivals per hour the mean wait is 1/3 hour, or 20 minutes. The
/// probability of waiting more than t hours is exp(−3t).
/// For the formulas, see <see href="https://www.itl.nist.gov/div898/handbook/eda/section3/eda3667.htm">
/// the exponential distribution in the NIST/SEMATECH handbook</see>.
/// </remarks>
public sealed class ExponentialDistribution : ContinuousDistribution
{
    /// <summary>Initializes an exponential distribution from its rate.</summary>
    /// <param name="rate">The average number of events in one unit of time. It is one over the mean, which SciPy calls the
    /// scale.</param>
    /// <exception cref="ArgumentOutOfRangeException">The rate is not positive and finite.</exception>
    public ExponentialDistribution(double rate)
    {
        Rate = ValidatePositive(rate, nameof(rate));
    }

    /// <summary>Fits an exponential distribution to independent waiting times by maximum likelihood.</summary>
    /// <remarks>
    /// <para>
    /// This estimates only the rate, which is one over the mean of the values. The distribution always starts at zero. Some
    /// programs can also estimate where it starts, which they call its location. To compare with them, fix the location at
    /// zero. In SciPy that is <c>expon.fit(values, floc=0)</c>, and its scale is one over the rate.
    /// </para>
    /// <para>
    /// If a value is negative, the status is <see cref="DistributionFitStatus.OutsideSupport"/>. Zero is a possible value. If
    /// every value is zero, the likelihood always rises with the rate, and the status is
    /// <see cref="DistributionFitStatus.NoMaximum"/>. It is <see cref="DistributionFitStatus.OutOfRange"/> if the mean is below
    /// about 5.6e-309, because the rate is then too large for a <see cref="double"/>.
    /// </para>
    /// </remarks>
    /// <param name="values">The waiting times, in any order.</param>
    /// <exception cref="EmptySequenceException">There are no values.</exception>
    /// <exception cref="NumericsArgumentException">A value is NaN or infinite.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics.Distributions;
    ///
    /// var fit = ExponentialDistribution.Fit([1, 2, 3]);
    /// double rate = fit.Distribution.Rate; // 1/2
    /// </code>
    /// </example>
    public static DistributionFit<ExponentialDistribution> Fit(ReadOnlySpan<double> values)
    {
        ValidateSample(values, nameof(values));
        var (smallest, largest) = VectorKernels.GetRange(values);

        if (smallest < 0.0)
        {
            return new(DistributionFitStatus.OutsideSupport, values.Length);
        }

        if (largest == 0.0)
        {
            return new(DistributionFitStatus.NoMaximum, values.Length);
        }

        var mean = Stats.Mean(values);

        // A mean below the normal range has fewer digits. Its reciprocal can be too large when the rate is not.
        var rate = double.IsNormal(mean) ? 1.0 / mean : GetExactRate(values);

        if (double.IsInfinity(rate))
        {
            return new(DistributionFitStatus.OutOfRange, values.Length);
        }

        var distribution = new ExponentialDistribution(rate);
        return new(distribution, distribution.SumLogDensities(values), values.Length);
    }

    /// <summary>Gets the rate, which is one over the mean.</summary>
    public double Rate { get; }

    /// <inheritdoc/>
    public override double Mean => 1.0 / Rate;

    /// <inheritdoc/>
    public override double Variance => 1.0 / Rate / Rate;

    /// <inheritdoc/>
    public override double StandardDeviation => 1.0 / Rate;

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private protected override double GetDensity(double x)
    {
        return x < 0.0 ? 0.0 : GetExponential(Rate, x, Rate);
    }

    private protected override double GetLogDensity(double x)
    {
        return x < 0.0 ? double.NegativeInfinity : Math.Log(Rate) - (Rate * x);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        if (x <= 0.0)
        {
            return (0.0, whole);
        }

        var events = Rate * x;

        if (events < 1.0)
        {
            var lower = GammaFunctions.OneMinusExpNegative(events) * whole;
            return (lower, whole - lower);
        }

        var upper = GetExponential(Rate, x, whole);
        return (whole - upper, upper);
    }

    private protected override double GetProbabilityBetween(double lower, double upper)
    {
        if (lower <= 0.0)
        {
            return GetTails(upper, 1.0).Lower;
        }

        // Given a wait of at least lower, the remaining wait has the same distribution. Using the
        // width directly keeps even the probability between adjacent values.
        return GetExponential(Rate, lower, GetTails(upper - lower, 1.0).Lower);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        return -(upper ? Math.Log(probability) : GammaFunctions.LogOnePlus(-probability)) / Rate;
    }

    /// <summary>Divides the number of values by their exact total, and rounds once.</summary>
    private static double GetExactRate(ReadOnlySpan<double> values)
    {
        var units = new ExactUnits<double>(values);
        var total = BigInteger.Zero;

        foreach (var value in values)
        {
            total += units.Count(value);
        }

        return ExactUnits.Divide(values.Length * units.PerOne, total);
    }

    /// <summary>Gets <c>exp(-λx)</c> times a factor, and corrects for the rounding of the product.</summary>
    internal static double GetExponential(double rate, double x, double factor)
    {
        var events = rate * x;

        // Beyond this not even the largest factor gives a number above zero. The rounding of a much larger product would
        // also be too large to correct for.
        return events > 1500.0
            ? 0.0
            : GammaFunctions.ScaledExp(-events, factor, 1.0) * (1.0 - Math.FusedMultiplyAdd(rate, x, -events));
    }
}
