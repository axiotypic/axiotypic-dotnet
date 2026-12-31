// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

/// <summary>The normal distribution, also called the Gaussian distribution.</summary>
/// <remarks>
/// The mean locates the center of the symmetric bell curve. The standard deviation sets its width. About 68% of
/// draws fall within one standard deviation of the mean and about 95% within two.
/// For the formulas, see <see href="https://www.itl.nist.gov/div898/handbook/eda/section3/eda3661.htm">
/// the normal distribution in the NIST/SEMATECH handbook</see>.
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.Statistics.Distributions;
///
/// var time = new NormalDistribution(mean: 50, standardDeviation: 10);
/// double middle = time.ProbabilityBetween(40, 60); // About 0.683
/// double late = time.UpperProbability(70);         // About 0.023
/// double cutoff = time.Quantile(0.95);             // About 66.45
/// </code>
/// Under this model, about 5% of times exceed the cutoff.
/// </example>
public sealed class NormalDistribution : ContinuousDistribution
{
    /// <summary>Initializes a normal distribution from its mean and standard deviation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The mean is not finite, or the standard deviation is not positive
    /// and finite.</exception>
    public NormalDistribution(double mean, double standardDeviation)
    {
        if (!double.IsFinite(mean))
        {
            throw new ArgumentOutOfRangeException(nameof(mean), mean, "The value must be finite.");
        }

        Mean = mean;
        StandardDeviation = ValidatePositive(standardDeviation, nameof(standardDeviation));
    }

    /// <summary>Gets the distribution with a mean of zero and a standard deviation of one.</summary>
    public static NormalDistribution Standard { get; } = new(0.0, 1.0);

    /// <summary>
    /// Creates the distribution that puts a value between <paramref name="lower"/> and <paramref name="upper"/> with
    /// probability <paramref name="level"/>, and leaves out the same probability on each side.
    /// </summary>
    /// <remarks>
    /// The mean is halfway between the ends. <see cref="ContinuousDistribution.GetInterval"/> gives the range back, apart
    /// from the rounding of the parameters.
    /// </remarks>
    /// <param name="lower">The lower end of the range.</param>
    /// <param name="upper">The upper end of the range, which is above the lower one.</param>
    /// <param name="level">The probability, such as 0.9 for a range with 5% below it and 5% above it.</param>
    /// <exception cref="ArgumentOutOfRangeException">An end is not finite, <paramref name="upper"/> is not above
    /// <paramref name="lower"/>, <paramref name="level"/> is not between 0 and 1, or no standard deviation in the range of
    /// a <see cref="double"/> fits.</exception>
    public static NormalDistribution FromInterval(double lower, double upper, double level)
    {
        IntervalFit.Validate(lower, upper, level, double.NegativeInfinity, double.PositiveInfinity);

        return new NormalDistribution(IntervalFit.GetCenter(lower, upper), IntervalFit.GetScale(lower, upper, level));
    }

    /// <summary>Fits a normal distribution to independent values by maximum likelihood.</summary>
    /// <remarks>
    /// <para>
    /// This estimates both parameters and fixes none. The mean is that of the values. The variance is the average of their
    /// squared distances from it, so it divides by the number of values n and equals
    /// <see cref="Stats.PopulationVariance{T}(ReadOnlySpan{T}, T?)"/>. On average this is (n − 1)/n times the variance that
    /// the values came from. <see cref="Stats.Variance{T}(ReadOnlySpan{T}, T?)"/> divides by n − 1 to correct for that.
    /// </para>
    /// <para>
    /// If the values are all the same, or there is only one, the status is
    /// <see cref="DistributionFitStatus.NoMaximum"/>. It is <see cref="DistributionFitStatus.OutOfRange"/> if values that
    /// differ are so close to zero that their standard deviation rounds to zero.
    /// </para>
    /// <para>
    /// Small differences between large values keep their digits. The mean itself is rounded to a <see cref="double"/>, and near
    /// 1e15 two of these are 0.125 apart. <see cref="DistributionFit{TDistribution}.LogLikelihood"/> belongs to the rounded
    /// mean.
    /// </para>
    /// </remarks>
    /// <param name="values">The values, in any order.</param>
    /// <exception cref="EmptySequenceException">There are no values.</exception>
    /// <exception cref="NumericsArgumentException">A value is NaN or infinite.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics.Distributions;
    ///
    /// var fit = NormalDistribution.Fit([1, 2, 3]);
    /// double mean = fit.Distribution.Mean;         // 2
    /// double variance = fit.Distribution.Variance; // 2/3
    /// </code>
    /// </example>
    public static DistributionFit<NormalDistribution> Fit(ReadOnlySpan<double> values)
    {
        ValidateSample(values, nameof(values));

        // This measures values that are close together from the one nearest zero, so the mean rounds only when that is
        // added back. A plain sum of large values would lose the digits in which they differ.
        var center = new SampleCenter<double, double>(values);

        if (center.IsConstant)
        {
            return new(DistributionFitStatus.NoMaximum, values.Length);
        }

        var mean = center.Origin + Math.ScaleB(center.MeanOffset, center.Exponent);
        var standardDeviation = SampleVariance.Create(values, values.Length).GetStandardDeviation();

        if (!(standardDeviation > 0.0 && double.IsFinite(standardDeviation)))
        {
            return new(DistributionFitStatus.OutOfRange, values.Length);
        }

        var distribution = new NormalDistribution(mean, standardDeviation);
        return new(distribution, distribution.SumLogDensities(values), values.Length);
    }

    /// <inheritdoc/>
    public override double Mean { get; }

    /// <inheritdoc/>
    public override double Variance => StandardDeviation * StandardDeviation;

    /// <inheritdoc/>
    public override double StandardDeviation { get; }

    /// <inheritdoc/>
    public override double Minimum => double.NegativeInfinity;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private protected override (double Lower, double Upper) GetCentralRange(double level)
    {
        var (distance, units) = IntervalFit.GetDistance(level);
        return IntervalFit.GetRange(Mean, StandardDeviation / units, distance);
    }

    private protected override double GetDensity(double x)
    {
        return NormalFunctions.Density(Standardize(x), StandardDeviation);
    }

    private protected override double GetLogDensity(double x)
    {
        var z = Standardize(x);
        var halfSquare = Math.Abs(z) > NormalFunctions.LargeQuotient ? GetLargeHalfSquare(x) : 0.5 * z * z;
        return -halfSquare - Math.Log(StandardDeviation) - NormalFunctions.LogSqrtTwoPi;
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        var z = Standardize(x);
        var beyond = NormalFunctions.Tail(Math.Abs(z)) * whole;
        return z > 0.0 ? (whole - beyond, beyond) : (beyond, whole - beyond);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        var z = NormalFunctions.UpperQuantile(probability);

        // The product alone can overflow.
        return Math.FusedMultiplyAdd(StandardDeviation, upper ? z : -z, Mean);
    }

    private protected override bool TrySampleMany(Span<double> destination, IRandomSource rng)
    {
        if (!NormalFunctions.HasFastQuantiles)
        {
            return false;
        }

        Span<double> block = stackalloc double[NormalFunctions.QuantileBlock];
        while (!destination.IsEmpty)
        {
            var count = Math.Min(block.Length, destination.Length);
            rng.FillOpen(block[..count]);
            NormalFunctions.UpperQuantiles(block, count);
            for (var i = 0; i < count; i++)
            {
                destination[i] = Math.FusedMultiplyAdd(StandardDeviation, -block[i], Mean);
            }

            destination = destination[count..];
        }

        return true;
    }

    private double GetLargeHalfSquare(double x)
    {
        // Halving everything keeps a difference that overflows in range. It is exact for numbers that large.
        var unit = double.IsInfinity(x - Mean) ? 0.5 : 1.0;
        var (value, mean) = (unit * x, unit * Mean);
        var difference = value - mean;

        // The rounding error of an infinite difference is not a number.
        return double.IsInfinity(difference) ? double.PositiveInfinity : NormalFunctions.LargeHalfSquare(
            difference,
            FloatingPointSummation<double>.RoundingError(value, -mean, difference),
            unit * StandardDeviation);
    }

    private double Standardize(double x)
    {
        var difference = x - Mean;

        return double.IsInfinity(difference)
            ? 2.0 * (((0.5 * x) - (0.5 * Mean)) / StandardDeviation)
            : difference / StandardDeviation;
    }
}
