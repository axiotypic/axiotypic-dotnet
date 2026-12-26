// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The beta distribution, for a share or a probability between 0 and 1. The larger the two shapes, the closer the values
/// are to the mean.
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

    // Only quantiles need this.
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
        if (x is 0.0 or 1.0)
        {
            return Math.Log(GetDensity(x));
        }

        var front = IsNearZero(x)
            ? _function.LogFrontAtEnd(Math.Log(x), isLower: true)
            : _function.LogFront(x, 1.0 - x, BetaDensity.ValueExcess(x, Alpha, Beta));
        return front - Math.Log(x) - GammaFunctions.LogOnePlus(-x);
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

        // The log odds are close to normal, as for the F distribution.
        var p = 0.5 / Alpha;
        var q = 0.5 / Beta;
        var z = NormalFunctions.UpperQuantile(probability);
        var logit = Math.Log(Alpha / Beta) + q - p + ((upper ? z : -z) * Math.Sqrt(2.0 * (p + q)));

        // Close to 1, a double can not hold a value as finely as its distance from 1. So solve for the smaller of the two.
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
