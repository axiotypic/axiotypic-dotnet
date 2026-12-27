// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

/// <summary>Storage and elimination strategy for the penalized mixed-model systems.</summary>
public enum MixedModelFactorization
{
    /// <summary>Use sparse elimination when group coordinates outnumber population coefficients, otherwise the dense system.</summary>
    Automatic,
    /// <summary>Use the full symmetric positive definite system.</summary>
    Dense,
    /// <summary>Use minimum-degree elimination and a sparse Cholesky factor.</summary>
    Sparse,
}
