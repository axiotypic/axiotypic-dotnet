// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The dose at which a fitted line reaches a target, with its approximate standard errors.</summary>
/// <remarks>
/// The standard errors replace the ratio of the two coefficients by a straight line near the estimate. They are too
/// small to be trusted if the slope is not clearly different from zero. <see cref="InverseResponse.Fieller"/> does not
/// need this approximation.
/// </remarks>
/// <param name="TransformedDose">The solution on the scale of the predictor, or NaN if the slope is zero.</param>
/// <param name="TransformedStandardError">Its standard error, or NaN if there is no solution.</param>
/// <param name="Dose">The dose, or NaN if no possible dose has the target.</param>
/// <param name="StandardError">The standard error of the dose, or NaN if there is no dose.</param>
/// <param name="IsExtrapolated">Whether the solution is outside the observed doses, or null if they are not known. The
/// data then say nothing about the shape of the curve at this dose.</param>
public readonly record struct InverseEstimate(double TransformedDose, double TransformedStandardError, double Dose,
    double StandardError, bool? IsExtrapolated)
{
    /// <summary>Whether a possible dose has the target.</summary>
    public bool IsIdentified => !double.IsNaN(Dose);
}
