// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Criterion for estimating the covariance of Gaussian group effects.</summary>
public enum MixedModelMethod
{
    /// <summary>Restricted maximum likelihood for Gaussian data, Laplace for counts.</summary>
    Automatic,
    /// <summary>Gaussian maximum likelihood with profiled residual variance.</summary>
    /// <remarks>
    /// See equation 34 of <see href="https://doi.org/10.18637/jss.v067.i01">Bates, Mächler, Bolker and Walker (2015)</see>.
    /// </remarks>
    MaximumLikelihood,
    /// <summary>Gaussian restricted maximum likelihood (REML).</summary>
    /// <remarks>
    /// See equation 41 of <see href="https://doi.org/10.18637/jss.v067.i01">Bates, Mächler, Bolker and Walker (2015)</see>.
    /// </remarks>
    RestrictedMaximumLikelihood,
    /// <summary>First-order Laplace approximation to the marginal count likelihood.</summary>
    /// <remarks>
    /// See equation 4 of <see href="https://doi.org/10.18637/jss.v070.i05">Kristensen, Nielsen, Berg, Skaug and Bell (2016)</see>.
    /// </remarks>
    Laplace,
    /// <summary>
    /// Adaptive Gauss–Hermite quadrature of the marginal count likelihood, for one varying block with one column.
    /// With several nodes it can be more accurate than Laplace when groups have few observations.
    /// </summary>
    /// <remarks>See equation 3 of <see href="https://doi.org/10.48550/arXiv.2310.01589">Stringer (2024)</see>.</remarks>
    AdaptiveQuadrature,
}
