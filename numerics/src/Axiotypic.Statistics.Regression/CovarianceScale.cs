// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>How generalized least squares interprets the supplied observation covariance.</summary>
public enum CovarianceScale
{
    /// <summary>The matrix is the covariance itself. The multiplier is one, even in a saturated fit.</summary>
    Known,

    /// <summary>The covariance is a common multiple of the matrix. Estimate it from the whitened residuals.</summary>
    Estimated,
}
