// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>A factorization A = Q R with about 32 digits, where the columns of Q are orthonormal and R is upper triangular.</summary>
/// <remarks>
/// It uses the modified method of Gram and Schmidt. The error in the right angles between the columns of Q is about 1e-32 times
/// the condition number, which <see cref="SmallestPart"/> limits, so one pass is enough. See
/// <see href="https://doi.org/10.1007/BF01934122">Björck (1967)</see>.
/// </remarks>
internal sealed class PairQr
{
    // Rounding hides a column if the others leave less than this share of it. Whitening with a covariance that is just above the
    // limit can cost about five of the 32 digits, so this keeps a few digits of every column that passes.
    private const double SmallestPart = 1e-20;

    private readonly PairColumns _basis;
    private readonly int[] _exponents;

    // R by rows. The power of two of each column of A is apart.
    private readonly DoublePair[] _upper;

    private PairQr(PairColumns basis)
    {
        _basis = basis;
        _exponents = [.. Enumerable.Range(0, basis.Count).Select(basis.Exponent)];
        _upper = new DoublePair[checked(basis.Count * basis.Count)];
    }

    /// <summary>Factors a matrix, or returns null if rounding hides one of its columns.</summary>
    /// <param name="matrix">The matrix, which the factorization replaces.</param>
    internal static PairQr? Create(PairColumns matrix)
    {
        var result = new PairQr(matrix);
        var p = matrix.Count;
        for (var j = 0; j < p; j++)
        {
            var length = matrix.Measure(j).Restore(-matrix.Exponent(j));
            var parts = new DoublePair[j];
            matrix.Remove(j, matrix, parts);
            for (var k = 0; k < j; k++)
            {
                result._upper[k * p + j] = parts[k];
            }

            var left = result._upper[j * p + j] = matrix.Normalize(j);
            if (!(left.High > SmallestPart * length))
            {
                return null;
            }
        }

        return result;
    }

    /// <summary>Takes the part that the columns of A explain out of a vector.</summary>
    /// <param name="vector">A matrix with one column.</param>
    /// <returns>The coefficients of that part.</returns>
    internal WidePair[] Solve(PairColumns vector)
    {
        var p = _exponents.Length;
        var values = new DoublePair[p];
        vector.Remove(0, _basis, values);
        SolveUpper(values);
        var result = new WidePair[p];
        for (var j = 0; j < p; j++)
        {
            result[j] = WidePair.From(values[j], vector.Exponent(0) - _exponents[j]);
        }

        return result;
    }

    /// <summary>Gets the inverse of R by rows. Its product with its transpose is the inverse of AᵀA.</summary>
    internal WidePair[] Invert()
    {
        var p = _exponents.Length;
        var result = new WidePair[_upper.Length];
        var column = new DoublePair[p];
        for (var k = 0; k < p; k++)
        {
            Array.Clear(column);
            column[k] = new DoublePair(1);
            SolveUpper(column);
            for (var j = 0; j < p; j++)
            {
                result[j * p + k] = WidePair.From(column[j], -_exponents[j]);
            }
        }

        return result;
    }

    private void SolveUpper(DoublePair[] values)
    {
        var p = values.Length;
        for (var j = p - 1; j >= 0; j--)
        {
            for (var k = j + 1; k < p; k++)
            {
                values[j] -= _upper[j * p + k] * values[k];
            }

            values[j] /= _upper[j * p + j];
        }
    }
}
