// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Formula for the covariance of the population coefficients in a mixed model.</summary>
public enum MixedCovarianceMethod
{
    /// <summary><see cref="Curvature"/> for counts, <see cref="KnownVariances"/> for Gaussian data.</summary>
    Automatic,
    /// <summary>The generalized least-squares formula, which takes the estimated variances of the groups as known.</summary>
    /// <remarks>
    /// For counts it uses the weights at the group modes. The standard errors are then too small if each group has few
    /// yes-or-no answers.
    /// </remarks>
    KnownVariances,
    /// <summary>The second derivatives of the log likelihood for all parameters, only for counts.</summary>
    /// <remarks>
    /// This includes the uncertainty of the group variances. It differences the exact gradient, as in section 3.3 of
    /// <see href="https://doi.org/10.48550/arXiv.2310.01589">Stringer (2024)</see>. That takes two evaluations of the
    /// gradient for each parameter. A direction in which the groups do not vary stays without variance.
    /// </remarks>
    Curvature,
}
