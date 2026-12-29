// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A correlation matrix and its lower Cholesky factor on the graph.</summary>
/// <remarks>
/// The diagonal entries of a correlation matrix are one, and the matrix is symmetric.
/// Only the entries below the diagonal need to be stored. For three variables the order
/// of the pairs is (1, 0), (2, 0), (2, 1), using zero-based indices.
/// </remarks>
public sealed class CorrelationExpr
{
    internal CorrelationExpr(Expr[][] lower, Expr correlations) =>
        (Cholesky, Correlations) = (new CholeskyExpr(lower), correlations);

    /// <summary>Gets the lower Cholesky factor in local coefficient order.</summary>
    public CholeskyExpr Cholesky { get; }
    /// <summary>Gets the number of local coefficients.</summary>
    public int Order => Cholesky.Order;
    /// <summary>Gets the ordinary correlations in strict lower-triangle order, row by row.</summary>
    public Expr Correlations { get; }
}
