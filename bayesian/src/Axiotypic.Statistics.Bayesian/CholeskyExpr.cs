// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The symbolic lower-triangular factor L of a correlation matrix L Lᵀ.</summary>
/// <remarks>
/// <para>
/// Multiplying a vector of independent standard normal values by L produces
/// standard normal components with the desired correlations. Multiplying each
/// component by its own standard deviation then sets its scale.
/// </para>
/// The entries above the diagonal of L are zero. Multiplying a vector of independent standard normal draws
/// by L gives a vector with the desired correlations. Lᵀ denotes L with rows and columns interchanged.
/// </remarks>
public sealed class CholeskyExpr
{
    private readonly Expr[][] _lower;

    internal CholeskyExpr(Expr[][] lower) => _lower = lower;

    /// <summary>Gets the number of rows and columns.</summary>
    public int Order => _lower.Length;

    /// <summary>Gets a zero-based entry, with zeros above the diagonal.</summary>
    public Expr this[int row, int column]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(row);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Order);
            ArgumentOutOfRangeException.ThrowIfNegative(column);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Order);
            return column > row ? Expr.Constant(0) : _lower[row][column];
        }
    }
}
