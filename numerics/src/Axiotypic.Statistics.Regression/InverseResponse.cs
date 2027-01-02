// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Regression;

/// <summary>Finds the dose at which a fitted curve reaches a target, and how uncertain that dose is.</summary>
/// <remarks>
/// <para>
/// A model gives a response for each dose. The question here is the other way round. For example, the dose at which
/// half of the subjects respond is where the linear predictor is <c>MeanLink.Logit.GetPredictor(0.5)</c>, which is
/// zero.
/// </para>
/// <para>
/// The solution is <c>(target - intercept) / slope</c>, a ratio of two estimates. If the slope could be zero, the ratio
/// could be any number. <see cref="Fieller"/> allows for that. <see cref="Delta"/> does not, and always gives an
/// interval, so prefer <see cref="Fieller"/> unless the slope is many standard errors from zero.
/// </para>
/// </remarks>
/// <example>
/// The dose with a probability of one half, and its 95% confidence set.
/// <code language="csharp">
/// using System;
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Regression;
///
/// double[] doses = [0.5, 1, 2, 4, 8];
/// var design = new DesignMatrixBuilder().Intercept().Continuous("log dose", Array.ConvertAll(doses, Math.Log)).Build();
/// var spec = GlmSpec.Create(design, Response.Binomial([1, 4, 9, 15, 19], 20), MeanLink.Logit, VarianceLaw.Binomial);
/// var line = LinearEstimatePair.From(Glm.Fit(spec).GetFitOrThrow().WithDispersion(Dispersion.Fixed(1)));
/// double half = MeanLink.Logit.GetPredictor(0.5);
/// double dose = InverseResponse.Estimate(line, half, DoseTransform.Log).Dose;                         // about 2.15
/// var set = InverseResponse.Fieller(line, half, line.GetCriticalValue(0.95), DoseTransform.Log);       // about 1.62 to 2.88
/// </code>
/// </example>
public static class InverseResponse
{
    /// <summary>Finds the dose at which the line reaches a target, with a standard error on each scale.</summary>
    /// <param name="estimates">The line.</param>
    /// <param name="targetOnLinkScale">The value of the linear predictor to find, such as
    /// <see cref="MeanLink.GetPredictor"/> of a mean. Subtract any offset.</param>
    /// <param name="transform">The transform that made the predictor from the dose.</param>
    /// <exception cref="ArgumentOutOfRangeException">The target is not finite.</exception>
    /// <exception cref="InvalidOperationException">A function of a custom transform gives an impossible
    /// value.</exception>
    /// <exception cref="OverflowException">The difference of the target and the intercept is too large for a
    /// double.</exception>
    public static InverseEstimate Estimate(LinearEstimatePair estimates, double targetOnLinkScale, DoseTransform transform)
    {
        var distance = CheckTarget(estimates, targetOnLinkScale, transform);
        // Keep the exponent separately. The solution can round to zero, or its product with the slope error
        // can overflow, even when the final standard error is in range.
        var d = new Scaled(distance, 0).Normalize();
        var b = new Scaled(estimates.Slope, 0).Normalize();
        var ratio = new Scaled(d.Value / b.Value, d.Exponent - b.Exponent);
        var solution = distance == 0 && estimates.Slope != 0 ? 0 : -ratio.Restore();
        if (!double.IsFinite(solution))
        {
            return new(double.NaN, double.NaN, double.NaN, double.NaN, null);
        }

        // The variance of the line at the solution, as a sum of two squares.
        var (first, second) = (Math.Sqrt(estimates.InterceptVariance), Math.Sqrt(estimates.SlopeVariance));
        var rho = estimates.Correlation;
        var norm = new ScaledNorm();
        norm.Add(new Scaled(rho * first, 0).Subtract(new Scaled(ratio.Value * second, ratio.Exponent)));
        norm.Add(new Scaled(Math.Sqrt((1 - rho) * (1 + rho)) * first, 0));
        var error = Math.Abs(norm.Length.Ratio(b));
        bool? isExtrapolated = estimates.Observed is { } seen ? solution < seen.Lower || solution > seen.Upper : null;
        if (!transform.HasDose(solution))
        {
            return new(solution, error, double.NaN, double.NaN, isExtrapolated);
        }

        var doseError = error == 0 ? 0 : error * transform.GetRate(solution);
        return new(solution, error, transform.GetDose(solution), doseError, isExtrapolated);
    }

    /// <summary>Calculates an interval of the same length on each side of the estimate.</summary>
    /// <remarks>
    /// This is the delta method. It treats the estimate as normally distributed, on the scale that you choose. The set
    /// is one range even if the slope is close to zero, where it can be far too short. A range that goes past one end of
    /// the possible doses stops there, and is a <see cref="ConfidenceSetKind.HalfLine"/>. The set is
    /// <see cref="ConfidenceSetKind.Unidentified"/> if there is no estimate.
    /// </remarks>
    /// <param name="estimates">The line.</param>
    /// <param name="targetOnLinkScale">The value of the linear predictor to find. Subtract any offset.</param>
    /// <param name="criticalValue">The number of standard errors on each side, such as
    /// <see cref="LinearEstimatePair.GetCriticalValue"/>.</param>
    /// <param name="transform">The transform that made the predictor from the dose.</param>
    /// <param name="scale">The scale on which the two sides have the same length.</param>
    /// <exception cref="ArgumentOutOfRangeException">The target is not finite, the critical value is not positive and
    /// finite, or the scale is not a named one.</exception>
    /// <exception cref="InvalidOperationException">A function of a custom transform gives an impossible
    /// value.</exception>
    /// <exception cref="OverflowException">A number is too large for a double.</exception>
    public static ConfidenceSet Delta(LinearEstimatePair estimates, double targetOnLinkScale, double criticalValue,
        DoseTransform transform, DoseScale scale)
    {
        CheckTarget(estimates, targetOnLinkScale, transform);
        CheckCriticalValue(criticalValue);
        if (!Enum.IsDefined(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale is unknown.");
        }

        var estimate = Estimate(estimates, targetOnLinkScale, transform);
        if (!estimate.IsIdentified)
        {
            return ConfidenceSet.Unidentified(transform);
        }

        var isTransformed = scale == DoseScale.Transformed;
        var (center, error) = isTransformed ? (estimate.TransformedDose, estimate.TransformedStandardError)
            : (estimate.Dose, estimate.StandardError);
        var (lower, upper) = (center - criticalValue * error, center + criticalValue * error);
        if (double.IsNaN(lower) || double.IsNaN(upper))
        {
            throw new OverflowException("The dose or its standard error is too large for a double.");
        }

        return isTransformed ? ConfidenceSet.FromTransformed(transform, new DoseRange(lower, upper))
            : ConfidenceSet.FromDoses(transform, lower, upper);
    }

    /// <summary>Finds every dose that a test of the line against the target does not reject.</summary>
    /// <remarks>
    /// <para>
    /// For each dose, compare the line with the target in units of its standard error at that dose. The set has the
    /// doses for which this ratio is at most the critical value. The ratio needs no approximation for the division by
    /// the slope, so the confidence level is that of the test itself. See
    /// <see href="https://doi.org/10.1111/j.2517-6161.1954.tb00159.x">Fieller (1954)</see>.
    /// </para>
    /// <para>
    /// The shape depends on the slope. If it is more than the critical value times its standard error from zero, the
    /// set is an interval. It contains the estimate but is not symmetric around it. If the slope is closer to zero, the
    /// set has no limit on at least one side. That is a correct result, because the data do not exclude a line that
    /// reaches the target only very far away.
    /// </para>
    /// The set can also contain doses outside the data, where the shape of the curve is an assumption.
    /// </remarks>
    /// <param name="estimates">The line.</param>
    /// <param name="targetOnLinkScale">The value of the linear predictor to find. Subtract any offset.</param>
    /// <param name="criticalValue">The largest accepted number of standard errors, such as
    /// <see cref="LinearEstimatePair.GetCriticalValue"/>.</param>
    /// <param name="transform">The transform that made the predictor from the dose.</param>
    /// <exception cref="ArgumentOutOfRangeException">The target is not finite, or the critical value is not positive
    /// and finite.</exception>
    /// <exception cref="InvalidOperationException">A function of a custom transform gives an impossible
    /// value.</exception>
    /// <exception cref="OverflowException">A number is too large for a double.</exception>
    public static ConfidenceSet Fieller(LinearEstimatePair estimates, double targetOnLinkScale, double criticalValue,
        DoseTransform transform)
    {
        var distance = CheckTarget(estimates, targetOnLinkScale, transform);
        CheckCriticalValue(criticalValue);
        var first = criticalValue * Math.Sqrt(estimates.InterceptVariance);
        var second = criticalValue * Math.Sqrt(estimates.SlopeVariance);
        if (!double.IsFinite(first) || !double.IsFinite(second))
        {
            throw new OverflowException("The critical value times a standard error is too large for a double.");
        }

        return ConfidenceSet.FromTransformed(transform, Invert(distance, estimates.Slope, first, second, estimates.Correlation));
    }

    // Solves (d + b w)² <= s² + 2 ρ s t w + t² w² for w. The two standard errors s and t include the critical value. The same
    // inequality is A w² + 2 B w + C <= 0.
    private static DoseRange[] Invert(double d, double b, double s, double t, double rho)
    {
        // Powers of two make the larger number of each pair about one, so no product overflows. They change no digit.
        var (first, second) = (GetExponent(Math.Max(Math.Abs(d), s)), GetExponent(Math.Max(Math.Abs(b), t)));
        (d, s, b, t) = (Math.ScaleB(d, -first), Math.ScaleB(s, -first), Math.ScaleB(b, -second), Math.ScaleB(t, -second));
        var a = (Math.Abs(b) - t) * (Math.Abs(b) + t);
        var c = (Math.Abs(d) - s) * (Math.Abs(d) + s);
        var half = b * d - rho * s * t;
        if (a == 0)
        {
            var limit = Unscale(-0.5 * c / half);
            return half switch
            {
                0 => c <= 0 ? [new(double.NegativeInfinity, double.PositiveInfinity)] : [],
                > 0 => [new(double.NegativeInfinity, limit)],
                _ => [new(limit, double.PositiveInfinity)],
            };
        }

        // B² - A C, written so that nothing cancels if A is positive.
        var difference = d * t - rho * b * s;
        var discriminant = difference * difference + (1 - rho) * (1 + rho) * s * s * a;
        if (a < 0 && discriminant <= 0)
        {
            return [new(double.NegativeInfinity, double.PositiveInfinity)];
        }

        // Adding two numbers of the same sign keeps the digits of both roots.
        var sum = -(half + Math.CopySign(Math.Sqrt(discriminant), half));
        var (one, other) = (Unscale(sum / a), sum == 0 ? 0 : Unscale(c / sum));
        var (lower, upper) = (Math.Min(one, other), Math.Max(one, other));
        if (a < 0)
        {
            return lower < upper ? [new(double.NegativeInfinity, lower), new(upper, double.PositiveInfinity)]
                : [new(double.NegativeInfinity, double.PositiveInfinity)];
        }

        // The line equals the target at the estimate, so rounding must not exclude it.
        var estimate = Unscale(d == 0 ? 0 : -d / b);
        return [new(Math.Min(lower, estimate), Math.Max(upper, estimate))];

        double Unscale(double value) => Math.ScaleB(value, first - second);
    }

    private static int GetExponent(double value) => value == 0 ? 0 : Math.ILogB(value);

    private static double CheckTarget(LinearEstimatePair estimates, double targetOnLinkScale, DoseTransform transform)
    {
        ArgumentNullException.ThrowIfNull(estimates);
        ArgumentNullException.ThrowIfNull(transform);
        if (!double.IsFinite(targetOnLinkScale))
        {
            throw new ArgumentOutOfRangeException(nameof(targetOnLinkScale), targetOnLinkScale, "The target must be finite.");
        }

        var distance = estimates.Intercept - targetOnLinkScale;
        return double.IsFinite(distance) ? distance
            : throw new OverflowException("The difference of the target and the intercept is too large for a double.");
    }

    private static void CheckCriticalValue(double criticalValue)
    {
        if (!(criticalValue > 0) || !double.IsFinite(criticalValue))
        {
            throw new ArgumentOutOfRangeException(nameof(criticalValue), criticalValue, "The critical value must be positive and finite.");
        }
    }
}
