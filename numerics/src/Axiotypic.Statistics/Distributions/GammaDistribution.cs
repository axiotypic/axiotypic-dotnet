// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The gamma distribution, for a positive amount such as a waiting time, a cost or a rate. The larger the shape, the
/// less it leans to one side.
/// </summary>
/// <remarks>
/// For shape a and rate b, the mean is a/b and the variance is a/b². If a formula uses a scale θ, pass 1/θ as the
/// rate.
/// With a whole number as the shape, it is the time until that many events, if events come at a constant average rate and
/// independently. A chi-squared distribution with ν degrees of freedom is the gamma distribution with a shape of ν / 2
/// and a rate of 1/2. The density at 0 is infinite for a shape below 1, the rate for a shape of 1, and otherwise 0.
/// For the formulas, see <see href="https://www.itl.nist.gov/div898/handbook/eda/section3/eda366b.htm">
/// the gamma distribution in the NIST/SEMATECH handbook</see>.
/// </remarks>
public sealed class GammaDistribution : ContinuousDistribution
{
    // The functions take twice the shape and twice the argument.
    private readonly double _degreesOfFreedom;
    private readonly double _stirlingError;

    /// <summary>Initializes a gamma distribution from its shape and its rate.</summary>
    /// <param name="shape">The shape, which is the square of the mean over the variance.</param>
    /// <param name="rate">The rate, which is the mean over the variance. Some software, such as SciPy, takes the scale
    /// instead, which is one over the rate.</param>
    /// <exception cref="ArgumentOutOfRangeException">The shape is outside 0.005 to 5e14, or the rate is not positive and
    /// finite.</exception>
    public GammaDistribution(double shape, double rate)
    {
        Shape = ValidateShape(shape, nameof(shape));
        Rate = ValidatePositive(rate, nameof(rate));
        _degreesOfFreedom = 2.0 * shape;
        _stirlingError = GammaFunctions.StirlingError(shape);
    }

    /// <summary>Gets the shape.</summary>
    public double Shape { get; }

    /// <summary>Gets the rate, which is one over the scale.</summary>
    public double Rate { get; }

    /// <inheritdoc/>
    public override double Mean => Shape / Rate;

    /// <inheritdoc/>
    public override double Variance => Shape / Rate / Rate;

    /// <inheritdoc/>
    public override double StandardDeviation => Math.Sqrt(Shape) / Rate;

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => double.PositiveInfinity;

    /// <summary>
    /// Creates the distribution that puts an amount between <paramref name="lower"/> and <paramref name="upper"/> with
    /// probability <paramref name="level"/>, and leaves out the same probability on each side.
    /// </summary>
    /// <remarks>
    /// The ratio of the two ends decides the shape, which this finds by a search.
    /// <see cref="ContinuousDistribution.GetInterval"/> gives the range back, apart from the rounding of the parameters.
    /// </remarks>
    /// <param name="lower">The lower end of the range, which is positive.</param>
    /// <param name="upper">The upper end of the range, which is above the lower one.</param>
    /// <param name="level">The probability, such as 0.9 for a range with 5% below it and 5% above it.</param>
    /// <exception cref="ArgumentOutOfRangeException">An end is not positive and finite, <paramref name="upper"/> is not
    /// above <paramref name="lower"/>, <paramref name="level"/> is not between 0 and 1, or no shape from 0.005 to 5e14
    /// fits with a positive finite rate.</exception>
    public static GammaDistribution FromInterval(double lower, double upper, double level)
    {
        IntervalFit.Validate(lower, upper, level, 0.0, double.PositiveInfinity);

        var tail = 0.5 * (1.0 - level);
        var logRatio = BetaDensity.LogRatio(lower, upper - lower, upper);

        // The variance of the logarithm is close to 1 / a + 1 / a² for a shape a. This solves that for a.
        var spread = IntervalFit.GetSpread(logRatio, level);
        var start = (1.0 + double.Hypot(1.0, 2.0 * spread)) / (2.0 * spread) / spread;

        // Only one shape fits. Suppose that two gamma distributions had the same probability in each of the three parts.
        // Their densities would then cross in every part, but the logarithm of their ratio is a ln(x) + b x + c, which
        // is zero at two points at most.
        var shape = IntervalFit.SolveShape(a => GetLogRatioOfQuantiles(a, tail) - logRatio, start);
        var rate = new GammaDistribution(shape, 1.0).UpperQuantile(tail) / upper;

        if (!(rate > 0.0 && double.IsFinite(rate)))
        {
            throw IntervalFit.NoFit(upper);
        }

        var distribution = new GammaDistribution(shape, rate);
        return IntervalFit.IsInside(shape) || IntervalFit.Fits(distribution, lower, upper, tail)
            ? distribution
            : throw IntervalFit.NoFit(upper);
    }

    private protected override double GetDensity(double x)
    {
        if (x <= 0.0)
        {
            return x < 0.0 || Shape > 1.0 ? 0.0 : Shape == 1.0 ? Rate : double.PositiveInfinity;
        }

        // For a shape of one, dividing the rounded front by a tiny x can overflow even though the rate is finite.
        return double.IsInfinity(x) ? 0.0
            : Shape == 1.0 ? ExponentialDistribution.GetExponential(Rate, x, Rate)
            : GetFront(x, Shape, x);
    }

    private protected override double GetLogDensity(double x)
    {
        if (x <= 0.0 || double.IsInfinity(x))
        {
            // The density is zero, the rate or infinite here.
            return Math.Log(GetDensity(x));
        }

        var events = Rate * x;

        if (Shape <= 1.0)
        {
            return ((Shape - 1.0) * Math.Log(x)) + (Shape * Math.Log(Rate)) - events - GammaFunctions.LogGamma(Shape);
        }

        if (double.IsInfinity(events))
        {
            return double.NegativeInfinity;
        }

        // The peak is where the rate times the value is a - 1.
        var s = Shape - 1.0;
        var logPeak = GammaFunctions.LogPeak(Shape, _stirlingError) + Math.Log(Rate);

        if (IsNearZero(events))
        {
            return logPeak + (s * (1.0 + Math.Log(Rate) + Math.Log(x) - Math.Log(s)));
        }

        // A large shape magnifies the rounding of the product.
        var rounding = Math.FusedMultiplyAdd(Rate, x, -events);
        return logPeak - (2.0 * GammaFunctions.HalfScaledDeviance(events, s)) - (rounding * ((events - s) / events));
    }

    private protected override double GetScaledDensity(double x, double whole)
    {
        return GetFront(x, Shape * whole, 1.0);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        if (x <= 0.0)
        {
            return (0.0, whole);
        }

        var argument = GetArgument(x);

        if (IsNearZero(argument))
        {
            var lower = GetFront(x, whole, 1.0);
            return (lower, whole - lower);
        }

        return double.IsInfinity(argument)
            ? (whole, 0.0)
            : GammaFunctions.TailsWithExcess(_degreesOfFreedom, argument, GetExcess(x), _stirlingError, whole);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        var start = GammaFunctions.EstimateLogQuantile(_degreesOfFreedom, _stirlingError, probability, upper);
        return SolvePositive(probability, upper, start - Math.Log(2.0) - Math.Log(Rate));
    }

    /// <summary>Gets <c>(λx)ᵃ exp(-λx) / Γ(a + 1)</c> times a factor and over a divisor.</summary>
    private double GetFront(double x, double factor, double divisor)
    {
        var argument = GetArgument(x);

        return IsNearZero(argument)
                ? GammaFunctions.FrontNearZero(_degreesOfFreedom, GetLogArgument(x), _stirlingError, factor, divisor)
            : double.IsInfinity(argument) ? 0.0
            : GammaFunctions.FrontWithExcess(_degreesOfFreedom, argument, GetExcess(x), _stirlingError, factor, divisor);
    }

    /// <summary>
    /// Gets whether twice the rate times a value is so near zero that it may have lost digits. Its logarithm has them.
    /// </summary>
    private static bool IsNearZero(double argument)
    {
        return argument < 1e-290;
    }

    private double GetArgument(double x)
    {
        // Twice the rate alone can overflow.
        return 2.0 * (Rate * x);
    }

    private double GetExcess(double x)
    {
        // Near the mean, rounding the product before subtracting the shape loses digits in both tails and the density.
        return 2.0 * Math.FusedMultiplyAdd(Rate, x, -Shape);
    }

    private double GetLogArgument(double x)
    {
        return Math.Log(2.0) + Math.Log(Rate) + Math.Log(x);
    }

    /// <summary>Gets the logarithm of the ratio of the two values with <paramref name="tail"/> beyond them.</summary>
    private static double GetLogRatioOfQuantiles(double shape, double tail)
    {
        var distribution = new GammaDistribution(shape, 1.0);
        var upper = distribution.UpperQuantile(tail);
        var lower = distribution.Quantile(tail);

        // The lower value can be too small for a double. Near zero the lower tail is xᵃ / Γ(a + 1).
        return lower > 1e-290
            ? BetaDensity.LogRatio(lower, upper - lower, upper)
            : Math.Log(upper) - ((Math.Log(tail) + GammaFunctions.LogGamma(shape + 1.0)) / shape);
    }
}
