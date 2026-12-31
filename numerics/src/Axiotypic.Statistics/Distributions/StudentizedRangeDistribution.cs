// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Integration;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The studentized range distribution, which the largest difference between several means follows when the groups do not
/// differ. Tukey's method uses it to compare every pair of means.
/// </summary>
/// <remarks>
/// <para>
/// Take one value for each group from the same normal distribution. The range is the largest value less the smallest one.
/// Divide it by an independent estimate of the standard deviation, whose square has a chi-squared distribution over its
/// degrees of freedom. The result has this distribution. With two groups it is √2 times the size of a t statistic.
/// </para>
/// <para>
/// To compare group means, divide the largest difference by the standard error of one mean. The degrees of freedom are
/// those of the pooled variance, which is the number of observations less the number of groups.
/// </para>
/// <para>
/// Each probability is an integral over the estimate of the standard deviation, of an integral over the largest value.
/// Both work with logarithms and add only positive numbers, so a small tail keeps its digits. For probabilities down to
/// 1e-224, the largest relative error found is 6e-14.
/// </para>
/// <para>
/// With more than two groups a probability takes about a millisecond, or up to about 15 with fewer than four degrees of
/// freedom. It can take longer with more than 100 groups. A quantile or a random draw takes several times as long.
/// </para>
/// <para>
/// See <see href="https://doi.org/10.2307/2347300">Lund and Lund (1983)</see>, algorithm AS 190, for the integrals. This
/// calculates them in another way.
/// </para>
/// </remarks>
/// <example>
/// The largest difference between three group means has a 5% chance of being more than 3.77 standard errors of a mean if
/// the groups do not differ, when 15 observations leave 12 degrees of freedom:
/// <code>
/// using Axiotypic.Statistics.Distributions;
///
/// var range = new StudentizedRangeDistribution(groups: 3, degreesOfFreedom: 12);
/// double critical = range.UpperQuantile(0.05);  // 3.773
/// double p = range.UpperProbability(4.5);       // 0.0200
/// </code>
/// </example>
public sealed class StudentizedRangeDistribution : ContinuousDistribution
{
    // Below this width, the probability of an interval comes from its density at several points.
    private const double NarrowWidth = 0.5;

    // The probability of a larger range is far too small for a double.
    private const double LargestRange = 60.0;

    // Below this range, the probability of a larger one is one to the last digit.
    private const double SmallestRange = 1e-9;

    // Two groups give √2 times the size of a t statistic.
    private readonly HalfStudentTDistribution? _pair;

    private readonly double _stirlingError;

    // The logarithm of the density of ln(S) at zero, where S is the estimate over the true standard deviation.
    private readonly double _logCenter;

    // A typical size of the largest of the values.
    private readonly double _largest;

    /// <summary>Initializes a studentized range distribution.</summary>
    /// <param name="groups">The number of groups, which is at least 2.</param>
    /// <param name="degreesOfFreedom">
    /// The degrees of freedom of the estimate of the standard deviation, which can be a fraction.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">There are fewer than two groups, or the degrees of freedom are outside
    /// 1 to 1e15.</exception>
    public StudentizedRangeDistribution(int groups, double degreesOfFreedom)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(groups, 2);
        if (degreesOfFreedom is not (>= 1.0 and <= 1e15))
        {
            throw new ArgumentOutOfRangeException(
                nameof(degreesOfFreedom), degreesOfFreedom, "The value must be between 1 and 1e15.");
        }

        Groups = groups;
        DegreesOfFreedom = degreesOfFreedom;
        _stirlingError = GammaFunctions.StirlingError(0.5 * degreesOfFreedom);
        _logCenter = (0.5 * Math.Log(degreesOfFreedom / Math.PI)) - _stirlingError;
        _largest = NormalFunctions.UpperQuantile(1.0 / groups);
        _pair = groups == 2 ? new HalfStudentTDistribution(degreesOfFreedom, Math.Sqrt(2.0)) : null;
    }

    /// <summary>Gets the number of groups.</summary>
    public int Groups { get; }

    /// <summary>Gets the degrees of freedom of the estimate of the standard deviation.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Gets the mean, or NaN for one degree of freedom.</summary>
    public override double Mean =>
        _pair is not null ? _pair.Mean
        : DegreesOfFreedom > 1.0
            ? NoncentralStudentTDistribution.GetMeanRatio(DegreesOfFreedom, _stirlingError) * GetMoment(1)
        : double.NaN;

    /// <summary>
    /// Gets the variance, which is infinite for two degrees of freedom or fewer, and NaN for one.
    /// </summary>
    public override double Variance
    {
        get
        {
            if (_pair is not null)
            {
                return _pair.Variance;
            }

            if (DegreesOfFreedom <= 2.0)
            {
                return DegreesOfFreedom > 1.0 ? double.PositiveInfinity : double.NaN;
            }

            // The variance of a product of two independent variables, the range and 1 / S.
            var mean = GetMoment(1);
            var variance = GetMoment(2) - (mean * mean);
            var excess = NoncentralStudentTDistribution.GetVarianceOfReciprocal(DegreesOfFreedom, _stirlingError);
            return (DegreesOfFreedom / (DegreesOfFreedom - 2.0) * variance) + (mean * mean * excess);
        }
    }

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    private protected override double GetDensity(double x)
    {
        return _pair is not null ? _pair.Density(x) : Math.Exp(GetLogDensity(x));
    }

    private protected override double GetLogDensity(double x)
    {
        return _pair is not null ? _pair.LogDensity(x)
            : x <= 0.0 || double.IsInfinity(x) ? double.NegativeInfinity
            : GetLogIntegral(x, Part.Density);
    }

    private protected override double GetScaledDensity(double x, double whole)
    {
        // The product of the value and the whole can overflow.
        return GammaFunctions.ScaledExp(GetLogDensity(x) + Math.Log(x), whole, 1.0);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        if (x <= 0.0)
        {
            return (0.0, whole);
        }

        if (double.IsPositiveInfinity(x))
        {
            return (whole, 0.0);
        }

        if (_pair is not null)
        {
            return (_pair.CumulativeProbability(x) * whole, _pair.UpperProbability(x) * whole);
        }

        // Integrate the smaller tail, because subtracting the larger one from the whole can lose all its digits. The first
        // choice is wrong only when neither is small.
        var isUpper = x >= Math.Max(1.0, 2.0 * _largest);
        var tail = GetTail(x, isUpper, whole);
        if (tail > 0.6 * whole)
        {
            isUpper = !isUpper;
            tail = GetTail(x, isUpper, whole);
        }

        return isUpper ? (whole - tail, tail) : (tail, whole - tail);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        if (_pair is not null)
        {
            return upper ? _pair.UpperQuantile(probability) : _pair.Quantile(probability);
        }

        if (!upper || probability == 0.0)
        {
            return SolvePositive(probability, upper, Math.Log(Math.Max(1.0, 2.0 * _largest)));
        }

        // Start from the value where the tails of all the pairs add up to the probability. In a small tail it is very close.
        var pair = new StudentTDistribution(DegreesOfFreedom).UpperQuantile(probability / Groups / (Groups - 1.0));
        return SolvePositive(probability, upper, Math.Min(690.0, Math.Log(Math.Sqrt(2.0) * pair)));
    }

    private double GetTail(double x, bool upper, double whole)
    {
        // Two values are more than w apart with a probability below exp(-w² / 4). Averaged over S and added up over the
        // pairs, that bounds the upper tail. Below this the tail is zero at any scale.
        const double SmallestLogTail = -1_000.0;
        if (upper && Math.Log(0.5 * Groups * (Groups - 1.0))
            - (0.5 * DegreesOfFreedom * (GetLogOfSum(x) - Math.Log(DegreesOfFreedom))) < SmallestLogTail)
        {
            return 0.0;
        }

        return GammaFunctions.ScaledExp(GetLogIntegral(x, upper ? Part.Upper : Part.Lower), whole, 1.0);
    }

    /// <summary>Gets the logarithm of the density or of one tail, as an integral over ln(S).</summary>
    private double GetLogIntegral(double x, Part part)
    {
        // Near zero, the lower tail and the density are constants times powers of x. The products of S and a smaller x
        // than this would have too few digits to integrate.
        const double Smallest = 1e-290;
        if (x < Smallest && part != Part.Upper)
        {
            var power = Groups - (part == Part.Lower ? 1.0 : 2.0);
            return GetLogIntegral(Smallest, part) + (power * Math.Log(x / Smallest));
        }

        // Far out the integrand is highest where S gives a range that is not extreme. Close to zero a large S is likelier.
        var weight = part == Part.Upper ? DegreesOfFreedom : DegreesOfFreedom + (Groups - 1.0);
        var start = 0.5 * (Math.Log(weight) - GetLogOfSum(x));
        return LogConcaveIntegral.GetLogIntegral(
            new ScaleIntegrand(this, x, part), start, 1.0 / Math.Sqrt(2.0 * weight));
    }

    /// <summary>Gets ln(ν + x² / 2). The square can overflow.</summary>
    private double GetLogOfSum(double x)
    {
        return x > 1e100 ? (2.0 * Math.Log(x)) - Math.Log(2.0) : Math.Log(DegreesOfFreedom + (0.5 * x * x));
    }

    /// <summary>Gets the mean of a power of the range of the values themselves.</summary>
    private double GetMoment(int power)
    {
        return Math.Exp(LogConcaveIntegral.GetLogIntegral(
            new MomentIntegrand(this, power), Math.Log(Math.Max(1.0, 2.0 * _largest)), 0.25));
    }

    /// <summary>Gets the logarithm of the density of ln(S).</summary>
    private double GetLogScaleDensity(double logScale)
    {
        // The deviance is s² - 1 - ln(s²), which is zero at one and positive elsewhere.
        var growth = GammaFunctions.ExpMinusOne(2.0 * logScale);
        var deviance = Math.Abs(logScale) < 0.2
            ? GammaFunctions.Deviance(growth, 1.0 + growth)
            : growth - (2.0 * logScale);
        return _logCenter - (0.5 * DegreesOfFreedom * deviance);
    }

    /// <summary>Gets the logarithm of the density of the range, or of the probability of one below or above it.</summary>
    private double GetLogRange(double range, Part part)
    {
        if (part == Part.Upper)
        {
            // With three groups or more, the probability of a smaller range is less than the square of the range.
            return range < SmallestRange ? 0.0
                : LogConcaveIntegral.GetLogIntegral(new UpperIntegrand(this, range), Math.Max(0.5 * range, _largest), 0.5);
        }

        if (part == Part.Lower)
        {
            return range > LargestRange ? 0.0
                : LogConcaveIntegral.GetLogIntegral(new LowerIntegrand(this, range), Math.Min(0.5 * range, _largest), 0.5);
        }

        return Math.Log(Groups) + Math.Log(Groups - 1.0) - (0.25 * range * range) - (2.0 * NormalFunctions.LogSqrtTwoPi)
            + LogConcaveIntegral.GetLogIntegral(new DensityIntegrand(this, range), 0.0, 0.5);
    }

    /// <summary>Gets the logarithm of the probability that a standard normal value is below a value.</summary>
    private static double GetLogCumulative(double y)
    {
        return y < 0.0 ? GetLogTail(-y) : GammaFunctions.LogOnePlus(-NormalFunctions.Tail(y));
    }

    /// <summary>Gets the logarithm of the upper tail of the standard normal distribution at a positive value.</summary>
    private static double GetLogTail(double y)
    {
        return Math.Log(NormalFunctions.ScaledTail(y)) - (0.5 * y * y);
    }

    /// <summary>
    /// Gets the logarithm of the probability that a standard normal value is within half a <paramref name="width"/> of a
    /// <paramref name="middle"/>.
    /// </summary>
    private static double GetLogBetween(double middle, double width)
    {
        middle = Math.Abs(middle);
        var half = 0.5 * width;

        if (width < NarrowWidth)
        {
            // Two tails would nearly cancel. The rule is symmetric, so its nodes come in pairs.
            var rule = GaussLegendreRule.Create(10);
            var sum = 0.0;
            for (var i = 5; i < 10; i++)
            {
                var distance = half * rule.Nodes[i];
                sum += rule.Weights[i] * Math.Cosh(middle * distance) * Math.Exp(-0.5 * distance * distance);
            }

            return Math.Log(width) + Math.Log(sum) - (0.5 * middle * middle) - NormalFunctions.LogSqrtTwoPi;
        }

        if (middle > half)
        {
            var near = GetLogTail(middle - half);
            return near + GammaFunctions.LogOnePlus(-Math.Exp(GetLogTail(middle + half) - near));
        }

        // The interval holds zero.
        var left = NormalFunctions.MagnitudeTails(half - middle, 0.5);
        var right = NormalFunctions.MagnitudeTails(half + middle, 0.5);
        var beyond = left.Beyond + right.Beyond;
        return beyond < 0.5 ? GammaFunctions.LogOnePlus(-beyond) : Math.Log(left.Within + right.Within);
    }

    private enum Part
    {
        Lower,
        Upper,
        Density,
    }

    /// <summary>The density of ln(S), times the density or a tail of the range at x S.</summary>
    private readonly struct ScaleIntegrand(StudentizedRangeDistribution distribution, double x, Part part) : ILogIntegrand
    {
        public double GetLogValue(double logScale)
        {
            // No integrand is highest at a range above √(2 ν), which is less than this.
            const double Unreachable = 1e9;

            var range = x * Math.Exp(logScale);
            var density = distribution.GetLogScaleDensity(logScale);
            return range > Unreachable ? double.NegativeInfinity
                : range == 0.0 ? (part == Part.Upper ? density : double.NegativeInfinity)
                : density + distribution.GetLogRange(range, part) + (part == Part.Density ? logScale : 0.0);
        }
    }

    /// <summary>A power of the range times its density, over the logarithm of the range.</summary>
    private readonly struct MomentIntegrand(StudentizedRangeDistribution distribution, int power) : ILogIntegrand
    {
        public double GetLogValue(double logRange)
        {
            var range = Math.Exp(logRange);
            return range > LargestRange ? double.NegativeInfinity
                : ((power + 1.0) * logRange) + distribution.GetLogRange(range, Part.Density);
        }
    }

    /// <summary>
    /// The density of the largest value at z, times the probability that the smallest is more than the range below it.
    /// </summary>
    private readonly struct UpperIntegrand(StudentizedRangeDistribution distribution, double range) : ILogIntegrand
    {
        public double GetLogValue(double z)
        {
            var others = distribution.Groups - 1.0;
            var below = GetLogCumulative(z);

            // Given that a value is below z, this is the probability that it is also more than the range below it.
            var logShare = GetLogCumulative(z - range) - below;
            var share = Math.Exp(logShare);
            var any = share < 1e-300
                ? Math.Log(others) + logShare
                : Math.Log(-GammaFunctions.ExpMinusOne(others * GammaFunctions.LogOnePlus(-share)));

            return Math.Log(distribution.Groups) - NormalFunctions.LogSqrtTwoPi - (0.5 * z * z) + (others * below) + any;
        }
    }

    /// <summary>The density of the largest value at z, with all the others less than the range below it.</summary>
    private readonly struct LowerIntegrand(StudentizedRangeDistribution distribution, double range) : ILogIntegrand
    {
        public double GetLogValue(double z)
        {
            return Math.Log(distribution.Groups) - NormalFunctions.LogSqrtTwoPi - (0.5 * z * z)
                + ((distribution.Groups - 1.0) * GetLogBetween(z - (0.5 * range), range));
        }
    }

    /// <summary>
    /// The density of the largest and the smallest value around their middle, with all the others between them, apart from
    /// factors that do not change with the middle.
    /// </summary>
    private readonly struct DensityIntegrand(StudentizedRangeDistribution distribution, double range) : ILogIntegrand
    {
        public double GetLogValue(double middle)
        {
            return ((distribution.Groups - 2.0) * GetLogBetween(middle, range)) - (middle * middle);
        }
    }
}
