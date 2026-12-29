// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>A least-squares fit of a straight line and the test of its slope against zero.</summary>
public readonly record struct LinearRegressionResult
{
    /// <summary>Gets the change in the fitted response per unit increase in the predictor.</summary>
    public required double Slope { get; init; }

    /// <summary>Gets the fitted response at zero, or zero for a line constrained to pass through the origin.</summary>
    public required double Intercept { get; init; }

    /// <summary>Gets whether the intercept was estimated.</summary>
    public required bool HasIntercept { get; init; }

    /// <summary>
    /// Gets Pearson's correlation with an estimated intercept. For a fit through the origin, returns the uncentered
    /// correlation (the cosine of the angle between the two vectors). A zero denominator gives NaN.
    /// </summary>
    public required double Correlation { get; init; }

    /// <summary>Gets the coefficient of determination, uncentered for a fit through the origin.</summary>
    /// <remarks>
    /// This is the square of <see cref="Correlation"/>. With an intercept and a varying response, it is the fraction
    /// of the observed variation around the mean explained by the line. A fit through the origin instead measures
    /// variation around zero.
    /// </remarks>
    public double RSquared => Correlation * Correlation;

    /// <summary>Gets the estimated standard deviation of the errors.</summary>
    /// <remarks>
    /// This measures scatter around the fitted line in the units of the response. The calculation divides the sum of
    /// squared residuals by the residual degrees of freedom and takes the square root.
    /// </remarks>
    public required double ResidualStandardDeviation { get; init; }

    /// <summary>Gets the standard error of the estimated slope.</summary>
    /// <remarks>
    /// This estimates how much the fitted slope would vary across repeated samples at the same predictor values. It
    /// has the same units as the slope.
    /// </remarks>
    public required double SlopeStandardError { get; init; }

    /// <summary>Gets the standard error of the intercept, or NaN when it was fixed.</summary>
    public required double InterceptStandardError { get; init; }

    /// <summary>Gets the number of pairs less the number of fitted coefficients.</summary>
    public required int DegreesOfFreedom { get; init; }

    /// <summary>Gets the alternative hypothesis about the slope.</summary>
    public required AlternativeHypothesis Alternative { get; init; }

    /// <summary>Gets the t statistic for a slope of zero.</summary>
    public required double Statistic { get; init; }

    /// <summary>Gets the p-value for a slope of zero.</summary>
    public required double PValue { get; init; }

    /// <summary>Gets the fitted response at <paramref name="x"/> using the reported coefficients.</summary>
    public double Predict(double x) => Math.FusedMultiplyAdd(Slope, x, Intercept);

    /// <summary>Gets the confidence interval for the slope, one-sided for a one-sided test.</summary>
    /// <returns>The ends of the interval. They are NaN if the slope or its standard error is. If the slope is too large
    /// for a <see cref="double"/>, an end that may still fit is NaN.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetSlopeConfidenceInterval(double level = 0.95)
    {
        return StudentTInference.GetConfidenceInterval(level, Slope, SlopeStandardError, DegreesOfFreedom, Alternative);
    }

    /// <summary>Gets the two-sided confidence interval for the intercept, or two NaNs when it was fixed.</summary>
    /// <returns>The ends of the interval. They are NaN if the intercept or its standard error is. If the intercept is
    /// too large for a <see cref="double"/>, an end that may still fit is NaN.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    public (double Lower, double Upper) GetInterceptConfidenceInterval(double level = 0.95)
    {
        return StudentTInference.GetConfidenceInterval(
            level, Intercept, InterceptStandardError, DegreesOfFreedom, AlternativeHypothesis.TwoSided);
    }
}
