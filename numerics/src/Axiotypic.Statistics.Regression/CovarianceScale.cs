// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Whether an <see cref="ObservationCovariance"/> gives the errors in full or only relative to each other.</summary>
/// <remarks>
/// <para>
/// Both choices give the same coefficients. They differ in the standard errors. <see cref="Known"/> takes them from the
/// covariance alone, so a model that fits badly does not have larger ones. <see cref="Estimated"/> multiplies the covariance
/// by a number that comes from the residuals.
/// </para>
/// <para>
/// There is no default, because the wrong choice gives wrong standard errors without a warning. For example, the identity
/// matrix with <see cref="Known"/> says that every error has a variance of exactly 1. Only with <see cref="Estimated"/> does
/// it give the standard errors of ordinary least squares.
/// </para>
/// </remarks>
public enum CovarianceScale
{
    /// <summary>The entries are the variances and covariances of the errors, in squared units of the response.</summary>
    Known,
    /// <summary>Only the ratios between the entries are known. The fit estimates the number that multiplies all of them.</summary>
    Estimated,
}
