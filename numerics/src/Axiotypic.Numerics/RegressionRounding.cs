// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>How far rounding could change the tests of a least-squares fit.</summary>
/// <param name="Movement">
/// How far rounding of the weights could move the fitted values, in residual standard deviations. This limits the change in any
/// estimate, in its standard errors. The solver calculates the residuals from the rounded weights, so rounding also makes them
/// longer. That cannot hide a large movement. If the residuals are mostly rounding, the result is at least the square root of
/// the residual degrees of freedom.
/// </param>
/// <param name="Factor">
/// The part of a standard error that rounding in the covariance factor could change. It does not depend on the response. This
/// is 2⁻⁵³ times the condition number of the design. The largest change in simulations was 1.22 times this.
/// </param>
internal readonly record struct RegressionRounding(double Movement, double Factor)
{
    /// <summary>The largest relative error of rounding to a double, 2⁻⁵³.</summary>
    public const double UnitRoundoff = 1.0 / (1L << 53);

    /// <summary>The largest movement and the largest change of the factor that a test may have.</summary>
    /// <remarks>
    /// If the movement is m, the standard error becomes too large by a part m² / (2 d), for d degrees of freedom.
    /// </remarks>
    public const double Largest = 0.01;

    /// <summary>
    /// How far the fitted values may still have to move when the solver stops a correction, and how far rounding in the residuals
    /// may move them.
    /// </summary>
    public const double Unfinished = Largest / 16;

    /// <summary>The largest residuals of a fit that is still perfect, as a part of its terms.</summary>
    /// <remarks>
    /// Rounding of the response can hide them, and the residuals of the rounded response are then zero. This is half of the
    /// digits of a double. The hidden residuals of a perfect fit to decimal numbers of ordinary size are far smaller.
    /// </remarks>
    public const double PerfectFit = 1.0 / (1 << 26);

    /// <summary>What to do when terms are far larger than what they add up to.</summary>
    public const string OriginAdvice =
        "Subtract an origin from each predictor that is far from zero, such as a year, and fit the model again.";

    /// <summary>What to do if large terms cancel because two predictors are nearly the same.</summary>
    public const string RepeatAdvice = " If two predictors nearly repeat each other, keep only one.";

    /// <summary>What a fit says if its movement is more than <see cref="Largest"/>.</summary>
    public const string LostDigits = "The fitted values add up from terms that are so much larger than the residuals " +
        "that rounding could change the tests. " + OriginAdvice + RepeatAdvice;

    /// <summary>What a fit says if rounding could change its covariance factor by more than <see cref="Largest"/>.</summary>
    public const string DependentColumns = "The columns of the design nearly depend on each other, so rounding could change " +
        "the standard errors. " + OriginAdvice + RepeatAdvice;

    public bool AllowsTests => Movement <= Largest && Factor <= Largest;

    /// <summary>Measures the rounding from the lengths of the columns that the solver used.</summary>
    /// <param name="estimates">The weights.</param>
    /// <param name="lengths">The length of each column of the design A, or a number that it cannot exceed.</param>
    /// <param name="factor">The covariance factor P R⁻¹, for the QR factorization A P = Q R.</param>
    /// <param name="residualNorm">The length of the residuals, which is not zero.</param>
    /// <param name="degreesOfFreedom">The residual degrees of freedom, which are not zero.</param>
    public static RegressionRounding Measure(in LeastSquares.Estimates estimates, ReadOnlySpan<Scaled> lengths,
        ReadOnlySpan<double> factor, Scaled residualNorm, int degreesOfFreedom)
    {
        var movement = GetMovement(estimates, lengths, residualNorm, degreesOfFreedom);
        var norm = new ScaledNorm();
        foreach (var length in lengths)
        {
            norm.Add(length);
        }

        return new(movement, norm.Length.Restore() * TensorPrimitives.Norm(factor) * UnitRoundoff);
    }

    /// <summary>Gets the movement alone, which needs no covariance factor.</summary>
    /// <remarks>
    /// Rounding the weight wⱼ moves the fitted values by at most 2⁻⁵³ |wⱼ| times the length of column j of the design that the
    /// solver used, whose predictors have other origins and units.
    /// </remarks>
    public static double GetMovement(in LeastSquares.Estimates estimates, ReadOnlySpan<Scaled> lengths, Scaled residualNorm,
        int degreesOfFreedom)
    {
        var sigma = residualNorm.Normalize();
        sigma = sigma with { Value = sigma.Value / Math.Sqrt(degreesOfFreedom) };
        return GetTerms(estimates, lengths, residualNorm).Ratio(sigma) * UnitRoundoff +
            (IsCorrected(estimates) ? 2 * Unfinished : 0);
    }

    /// <summary>Adds up the lengths of the terms whose weights have rounding.</summary>
    public static Scaled GetTerms(in LeastSquares.Estimates estimates, ReadOnlySpan<Scaled> lengths, Scaled residualNorm = default)
    {
        var (_, large, small, _, exponent) = estimates;
        var corrected = IsCorrected(estimates);

        // If a few responses are more than 2⁹⁰⁰ times as large as others, the solver finds a second set of weights for those
        // below one. A rounded weight of the first set would leave residuals of about 2⁻⁵³ or more. Far smaller residuals show
        // that the first set has no rounding. A correction holds the rounding of the first set, so only its own is left.
        var first = small is null || (!corrected && residualNorm.Normalize().Exponent >= -Scaled.SplitExponent);
        var weights = new Scaled[large.Length];
        for (var j = 0; j < weights.Length; j++)
        {
            weights[j] = new Scaled(first ? large[j] : 0, exponent).AddSmall(small?[j] ?? 0);
        }

        return Scaled.SumOfMagnitudes(weights, lengths);
    }

    /// <summary>Gets the length of a vector whose values can be of any size.</summary>
    public static Scaled GetLength(ReadOnlySpan<double> values)
    {
        var norm = new ScaledNorm();
        foreach (var value in values)
        {
            norm.Add(new Scaled(value, 0).Normalize());
        }

        return norm.Length;
    }

    /// <summary>Whether the terms are small enough for the residuals of a corrected fit.</summary>
    /// <remarks>
    /// The solver adds up each residual with compensation. For p columns, the rounding of all residuals together is at most
    /// (4 p 2⁻⁵³)² times the sum of the lengths of the terms. See Ogita, Rump and Oishi (2005), Accurate sum and dot product,
    /// https://doi.org/10.1137/030601818.
    /// </remarks>
    /// <param name="movement">The movement of the first set of weights alone, for the residuals of the corrected fit.</param>
    /// <param name="columns">The number of columns.</param>
    public static bool KeepsResiduals(double movement, int columns) =>
        16.0 * columns * columns * UnitRoundoff * movement <= Unfinished;

    /// <summary>Whether the second set of weights holds the digits that the first one lost.</summary>
    /// <remarks>
    /// The solver has two sets of weights in two cases. It splits a response at two to the power of SplitExponent, and then uses
    /// that as the scale. It never corrects a response of that size.
    /// </remarks>
    public static bool IsCorrected(in LeastSquares.Estimates estimates) =>
        estimates.SmallWeights is not null && estimates.ResponseExponent != Scaled.SplitExponent;
}
