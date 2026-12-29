// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Criterion for estimating the covariance of Gaussian group effects.</summary>
/// <remarks>
/// A mixed model treats the group deviations as unobserved random quantities. A marginal likelihood
/// averages the likelihood over these possible deviations. Gaussian models allow an exact calculation.
/// For counts, the solver approximates this average.
/// </remarks>
public enum MixedModelMethod
{
    /// <summary>Restricted maximum likelihood for Gaussian data, Laplace for counts.</summary>
    Automatic,
    /// <summary>Gaussian maximum likelihood with profiled residual variance.</summary>
    /// <remarks>
    /// <para>
    /// Use maximum likelihood (ML) when comparing Gaussian models with different population terms.
    /// The solver chooses the best residual variance for each set of group variance parameters.
    /// </para>
    /// See equation 34 of <see href="https://doi.org/10.18637/jss.v067.i01">Bates, Mächler, Bolker and Walker (2015)</see>.
    /// </remarks>
    MaximumLikelihood,
    /// <summary>Gaussian restricted maximum likelihood (REML).</summary>
    /// <remarks>
    /// <para>
    /// Restricted maximum likelihood accounts for estimating the population coefficients when estimating
    /// variances. Use the same population design when comparing restricted likelihoods.
    /// </para>
    /// See equation 41 of <see href="https://doi.org/10.18637/jss.v067.i01">Bates, Mächler, Bolker and Walker (2015)</see>.
    /// </remarks>
    RestrictedMaximumLikelihood,
    /// <summary>First-order Laplace approximation to the marginal count likelihood.</summary>
    /// <remarks>
    /// <para>
    /// The Laplace method approximates the integrand with a bell-shaped curve around its peak. It can be
    /// inaccurate for small groups, especially with binary data.
    /// </para>
    /// See equation 4 of <see href="https://doi.org/10.18637/jss.v070.i05">Kristensen, Nielsen, Berg, Skaug and Bell (2016)</see>.
    /// </remarks>
    Laplace,
    /// <summary>
    /// Adaptive Gauss–Hermite quadrature of the marginal count likelihood, for one varying block with one column.
    /// With several nodes it can be more accurate than Laplace when groups have few observations.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For each group the solver evaluates the integrand at a set of points called nodes. It positions
    /// them around the group's conditional mode. One node gives the Laplace approximation.
    /// </para>
    /// See equation 3 of <see href="https://doi.org/10.48550/arXiv.2310.01589">Stringer (2024)</see>.</remarks>
    AdaptiveQuadrature,
}
