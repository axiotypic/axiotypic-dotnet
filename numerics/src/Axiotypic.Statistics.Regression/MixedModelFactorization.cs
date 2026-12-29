// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>Storage and elimination strategy for the penalized mixed-model systems.</summary>
/// <remarks>
/// Each observed group contributes one coordinate per varying coefficient. For example, 40 groups
/// with a varying intercept and slope contribute 80 coordinates. Dense storage keeps a full matrix.
/// Sparse storage can save memory when few groups occur together. Both solve the same statistical model.
/// </remarks>
public enum MixedModelFactorization
{
    /// <summary>Use sparse elimination when group coordinates outnumber population coefficients, otherwise the dense system.</summary>
    Automatic,
    /// <summary>Use the full symmetric positive definite system.</summary>
    /// <remarks>With more than 46,340 group coordinates the matrix does not fit in an array, and the fit returns
    /// <see cref="NotConverged"/> with zero iterations.</remarks>
    Dense,
    /// <summary>Use minimum-degree elimination and a sparse Cholesky factor.</summary>
    /// <remarks>
    /// See sections 5.4 and 8.4 of <see href="https://doi.org/10.1017/S0962492916000076">Davis, Rajamanickam and Sid-Lakhdar (2016)</see>.
    /// </remarks>
    Sparse,
}
