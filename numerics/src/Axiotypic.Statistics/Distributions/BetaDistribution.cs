// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Distributions;

/// <summary>
/// The beta distribution, for a share or a probability between 0 and 1. Increasing both shapes in the same proportion
/// concentrates the values around the same mean.
/// </summary>
/// <remarks>
/// Suppose that every probability of a success is equally likely at first. After s successes and f failures, the
/// probability has the beta distribution with the shapes s + 1 and f + 1. The density at 0 is infinite for an
/// <see cref="Alpha"/> below 1, <see cref="Beta"/> for an <see cref="Alpha"/> of 1, and otherwise 0. At 1 the two shapes
/// swap.
/// </remarks>
public sealed class BetaDistribution : ContinuousDistribution
{
    private readonly BetaFunction _function;

    // Quantiles alone need the mirror distribution and the tails at 0.5.
    private Halves? _halves;

    /// <summary>Initializes a beta distribution from its two shapes.</summary>
    /// <param name="alpha">The first shape. The larger it is, the closer the values are to 1.</param>
    /// <param name="beta">The second shape. The larger it is, the closer the values are to 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">A shape is outside 0.005 to 5e14.</exception>
    public BetaDistribution(double alpha, double beta)
    {
        Alpha = ValidateShape(alpha, nameof(alpha));
        Beta = ValidateShape(beta, nameof(beta));
        _function = new BetaFunction(alpha, beta);
    }

    /// <summary>Gets the first shape.</summary>
    public double Alpha { get; }

    /// <summary>Gets the second shape.</summary>
    public double Beta { get; }

    /// <inheritdoc/>
    public override double Mean => Alpha / (Alpha + Beta);

    /// <inheritdoc/>
    public override double Variance => Mean * (Beta / (Alpha + Beta)) / (Alpha + Beta + 1.0);

    /// <inheritdoc/>
    public override double Minimum => 0.0;

    /// <inheritdoc/>
    public override double Maximum => 1.0;

    /// <summary>
    /// Creates the distribution that puts a share between <paramref name="lower"/> and <paramref name="upper"/> with
    /// probability <paramref name="level"/>, and leaves out the same probability on each side.
    /// </summary>
    /// <remarks>
    /// This finds both shapes by a search.
    /// <see cref="ContinuousDistribution.GetInterval"/> gives the range back, apart from the rounding of the parameters.
    /// </remarks>
    /// <param name="lower">The lower end of the range, which is more than 0.</param>
    /// <param name="upper">The upper end of the range, which is above the lower one and less than 1.</param>
    /// <param name="level">The probability, such as 0.9 for a range with 5% below it and 5% above it.</param>
    /// <exception cref="ArgumentOutOfRangeException">An end is not between 0 and 1, <paramref name="upper"/> is not above
    /// <paramref name="lower"/>, <paramref name="level"/> is not between 0 and 1, or no shapes from 0.005 to 5e14 fit,
    /// because the ends are too close together or too far apart.</exception>
    public static BetaDistribution FromInterval(double lower, double upper, double level)
    {
        IntervalFit.Validate(lower, upper, level, 0.0, 1.0);

        var tail = 0.5 * (1.0 - level);

        // For large shapes the log odds are approximately normal with mean ln(α / β) and variance 1 / α + 1 / β.
        var (lowerLogit, upperLogit) = (GetLogit(lower), GetLogit(upper));
        var spread = IntervalFit.GetSpread(upperLogit - lowerLogit, level);
        var odds = Math.Exp(0.5 * (lowerLogit + upperLogit));
        var previousBeta = IntervalFit.ClampShape((1.0 + (1.0 / odds)) / spread / spread);
        var alpha = IntervalFit.ClampShape((1.0 + odds) / spread / spread);

        // For each β, one α puts the right probability below the range, because that probability falls as α rises. Only
        // one of these pairs also puts it above the range. Suppose that two beta distributions had the same probability
        // in each of the three parts. Their densities would then cross in every part, but the logarithm of their ratio is
        // a ln(x) + b ln(1 - x) + c, which is zero at two points at most.
        var beta = IntervalFit.SolveShape(
            value =>
            {
                alpha = SolveAlpha(value, alpha * (value / previousBeta));
                previousBeta = value;
                return IntervalFit.LogRatioOfTails(new BetaDistribution(alpha, value).GetTails(upper, 1.0).Upper, tail);
            },
            previousBeta);

        alpha = SolveAlpha(beta, alpha * (beta / previousBeta));

        var distribution = new BetaDistribution(alpha, beta);
        return (IntervalFit.IsInside(alpha) && IntervalFit.IsInside(beta))
            || IntervalFit.Fits(distribution, lower, upper, tail)
                ? distribution
                : throw IntervalFit.NoFit(upper);

        double SolveAlpha(double beta, double start)
        {
            return IntervalFit.SolveShape(
                value => IntervalFit.LogRatioOfTails(new BetaDistribution(value, beta).GetTails(lower, 1.0).Lower, tail),
                start);
        }
    }

    private protected override double GetDensity(double x)
    {
        if (x is <= 0.0 or >= 1.0)
        {
            var (shape, otherShape) = x <= 0.0 ? (Alpha, Beta) : (Beta, Alpha);
            return x is < 0.0 or > 1.0 || shape > 1.0 ? 0.0 : shape == 1.0 ? otherShape : double.PositiveInfinity;
        }

        // Divide by the larger of the two factors first, because the smaller one can be tiny.
        var rest = 1.0 - x;
        return GetFront(x, 1.0 / Math.Max(x, rest), Math.Min(x, rest));
    }

    private protected override double GetLogDensity(double x)
    {
        if (x is <= 0.0 or >= 1.0)
        {
            return Math.Log(GetDensity(x));
        }

        var rest = 1.0 - x;
        var isLower = x < rest;
        var (share, shape, otherShape) = isLower ? (x, Alpha, Beta) : (rest, Beta, Alpha);

        if (shape < 4.0 && share < 0.1)
        {
            // Near an end the exponent below is close to a multiple of the logarithm of the share. For a small shape that
            // multiple is near one, and dividing by the share cancels most of it. So collect the two first.
            return _function.LogScale
                + _function.FrontExponentAtEnd(0.0, isLower)
                + ((shape - 1.0) * Math.Log(share))
                + ((otherShape - 1.0) * GammaFunctions.LogOnePlus(-share));
        }

        var exponent = IsNearZero(x)
            ? _function.FrontExponentAtEnd(Math.Log(x), isLower: true)
            : _function.FrontExponent(x, rest, BetaDensity.ValueExcess(x, Alpha, Beta));
        return _function.LogScale + exponent - Math.Log(x) - GammaFunctions.LogOnePlus(-x);
    }

    private protected override double GetScaledDensity(double x, double whole)
    {
        return x >= 1.0 ? 0.0 : GetFront(x, whole, 1.0 - x);
    }

    private protected override (double Lower, double Upper) GetTails(double x, double whole)
    {
        return x <= 0.0 ? (0.0, whole)
            : x >= 1.0 ? (whole, 0.0)
            : IsNearZero(x) ? _function.TailsAtEnd(Math.Log(x), isLower: true, whole)
            : _function.Tails(x, 1.0 - x, BetaDensity.ValueExcess(x, Alpha, Beta), whole);
    }

    private protected override double GetQuantile(double probability, bool upper)
    {
        if (probability == 0.0)
        {
            return upper ? 1.0 : 0.0;
        }

        // For large shapes the log odds are approximately normal, as is the logarithm of an F value.
        var p = 0.5 / Alpha;
        var q = 0.5 / Beta;
        var z = NormalFunctions.UpperQuantile(probability);
        var logit = Math.Log(Alpha / Beta) + q - p + ((upper ? z : -z) * Math.Sqrt(2.0 * (p + q)));

        // Close to 1, the distance from 1 has more precision than the value. Solve for the smaller of the two.
        var halves = _halves ??= new Halves(this);
        var isAboveHalf = upper ? probability < halves.Tails.Upper : probability > halves.Tails.Lower;
        return isAboveHalf
            ? 1.0 - halves.Mirror.SolvePositive(probability, !upper, GetLogOfShare(-logit))
            : SolvePositive(probability, upper, GetLogOfShare(logit));
    }

    /// <summary>
    /// Gets whether a value is too small for a normal number. Its product with a ratio of the shapes then loses digits,
    /// which its logarithm has.
    /// </summary>
    private static bool IsNearZero(double x)
    {
        return x < DoubleConstants.SmallestNormal;
    }

    private static double GetLogit(double x)
    {
        return Math.Log(x) - GammaFunctions.LogOnePlus(-x);
    }

    /// <summary>Gets the logarithm of the share with the given log odds.</summary>
    private static double GetLogOfShare(double logit)
    {
        return Math.Min(logit, 0.0) - GammaFunctions.LogOnePlus(Math.Exp(-Math.Abs(logit)));
    }

    /// <summary>Gets <c>xᵅ (1 - x)ᵝ / B(α, β)</c> times a factor and over a divisor.</summary>
    private double GetFront(double x, double factor, double divisor)
    {
        return IsNearZero(x)
            ? _function.FrontAtEnd(Math.Log(x), isLower: true, factor, divisor)
            : _function.Front(x, 1.0 - x, BetaDensity.ValueExcess(x, Alpha, Beta), factor, divisor);
    }

    /// <summary>The tails on each side of a half, and the distribution of 1 minus a value.</summary>
    private sealed class Halves(BetaDistribution distribution)
    {
        public (double Lower, double Upper) Tails { get; } = distribution.GetTails(0.5, 1.0);

        public BetaDistribution Mirror { get; } = new(distribution.Beta, distribution.Alpha);
    }
}
