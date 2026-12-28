// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>Criterion for estimating the covariance of Gaussian group effects.</summary>
public enum MixedModelMethod
{
    /// <summary>Restricted maximum likelihood for Gaussian data, Laplace for counts.</summary>
    Automatic,
    /// <summary>Gaussian maximum likelihood with profiled residual variance.</summary>
    MaximumLikelihood,
    /// <summary>Gaussian restricted maximum likelihood (REML).</summary>
    RestrictedMaximumLikelihood,
    /// <summary>First-order Laplace approximation to the marginal count likelihood.</summary>
    Laplace,
    /// <summary>
    /// Adaptive Gauss–Hermite quadrature of the marginal count likelihood, for one varying block with one column.
    /// With several nodes it can be more accurate than Laplace when groups have few observations.
    /// </summary>
    AdaptiveQuadrature,
}
