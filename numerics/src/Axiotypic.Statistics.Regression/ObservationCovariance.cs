// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Regression;

/// <summary>A positive definite covariance matrix with the same row identities on both axes.</summary>
/// <remarks>The matrix and identities are copied. The factor can be reused across designs for the same rows.</remarks>
public sealed class ObservationCovariance
{
    private readonly int[] _rowIds;
    private readonly double[] _values;

    /// <summary>Copies and factors the observation covariance in the given order.</summary>
    /// <param name="rowIds">A distinct nonnegative identifier for each observation.</param>
    /// <param name="covariance">A finite symmetric matrix with one row and column per identifier.</param>
    /// <exception cref="ArgumentException">The identifiers are empty, repeated or negative, the dimensions differ, or
    /// the matrix is not finite, exactly symmetric and numerically positive definite.</exception>
    /// <exception cref="OverflowException">The matrix has too many entries for an array.</exception>
    public ObservationCovariance(ReadOnlySpan<int> rowIds, ReadOnlyTensorSpan<double> covariance)
    {
        var n = rowIds.Length;
        if (n == 0 || covariance.Rank != 2 || covariance.Lengths[0] != n || covariance.Lengths[1] != n)
            throw new ArgumentException("Expected one row and column for each observation, and at least one observation.",
                nameof(covariance));

        var seen = new HashSet<int>();
        foreach (var id in rowIds)
        {
            if (id < 0 || !seen.Add(id))
                throw new ArgumentException("Expected distinct nonnegative row identifiers.", nameof(rowIds));
        }

        _rowIds = rowIds.ToArray();
        _values = new double[checked(n * n)];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                var entry = covariance[i, j];
                if (!double.IsFinite(entry) || (j < i && entry != _values[j * n + i]))
                    throw new ArgumentException("Expected a finite symmetric matrix.", nameof(covariance));
                _values[i * n + j] = entry;
            }
        }

        if (!CholeskyFactorization.TryCreate(Matrix, out var factor))
            throw new ArgumentException("Expected a positive definite matrix.", nameof(covariance));

        // A singular matrix can leave a small positive pivot after rounding the preceding square roots.
        for (var i = 0; i < n; i++)
        {
            if (factor.GetLDiagonal(i) <= Math.Sqrt(DesignRank.DefaultTolerance) * Math.Sqrt(_values[i * n + i]))
                throw new ArgumentException("A row has no variance left apart from rounding.", nameof(covariance));
        }

        Factor = factor;
    }

    /// <summary>Gets the identifiers in the order of both axes.</summary>
    public ReadOnlySpan<int> RowIds => _rowIds;

    /// <summary>Gets the supplied covariance before any estimated scale is applied.</summary>
    public ReadOnlyTensorSpan<double> Matrix => new(_values, [_rowIds.Length, _rowIds.Length]);

    internal CholeskyFactorization Factor { get; }

    internal void CheckRows(ReadOnlySpan<int> rowIds, int count)
    {
        if (rowIds.Length != count || !rowIds.SequenceEqual(RowIds))
            throw new ArgumentException("The row identifiers must match the covariance in number and order.", nameof(rowIds));
    }
}
