// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>
/// Converts between unconstrained numbers and the lower Cholesky factor L of a correlation matrix L Lᵀ.
/// </summary>
/// <remarks>
/// <para>
/// A matrix of order q has q(q − 1)/2 coordinates, one for each entry below the diagonal, row by row. Each is
/// ln((1 + c) / (1 − c)), where c is a partial correlation. This is twice the Fisher transform of c, so Stan's
/// unconstrained coordinate is half of it. Any finite coordinates give a valid factor, unless a diagonal entry is too close
/// to zero for double precision.
/// </para>
/// <para>
/// The partial correlation in row i and column j allows only for the variables before j.
/// <see cref="ColumnStatistics.PartialCorrelationMatrix{T}(in ReadOnlyTensorSpan{T}, CorrelationMethod)"/>
/// allows for all the others.
/// </para>
/// </remarks>
public static class CorrelationCholesky
{
    // How far the length of a row can be from one. Each entry adds rounding of at most 2^-51 to the length: a hyperbolic
    // cosine and a division when the row is written, and a hypotenuse when it is checked. The errors of a long row can
    // all have the same sign.
    private const double LeastLengthTolerance = 1e-12;
    private const double LengthTolerancePerEntry = 1.0 / (1L << 51);

    /// <summary>Writes the factor for the given coordinates, with zeros above the diagonal.</summary>
    /// <param name="t">Exactly q(q − 1)/2 finite coordinates, for a factor of order q.</param>
    /// <param name="lower">A square destination, which can have padding or be transposed. Its elements must be distinct
    /// and must not overlap the coordinates.</param>
    /// <exception cref="NumericsArgumentException">The shapes do not match, a coordinate is not finite, or the
    /// destination overlaps itself or the coordinates.</exception>
    /// <exception cref="ArithmeticException">A diagonal entry is smaller than the smallest positive normal
    /// <see cref="double"/>.</exception>
    /// <remarks>An exception leaves the destination unchanged.</remarks>
    public static void Constrain(ReadOnlySpan<double> t, TensorSpan<double> lower)
    {
        var (order, _) = DenseMatrix.Shape<double>(lower, square: true);
        CheckCount(t.Length, order, nameof(t));
        if (!VectorKernels.AllFinite(t))
        {
            throw new NumericsArgumentException("All coordinates must be finite.", nameof(t));
        }

        TensorViews.ValidateDestination(lower);
        if (!t.IsEmpty)
        {
            MatrixOutput.Disjoint(new ReadOnlyTensorSpan<double>(t, [t.Length, 1]), lower);
        }

        Write(t, lower);
    }

    /// <summary>Writes the coordinates of a factor. This is the inverse of <see cref="Constrain"/>.</summary>
    /// <param name="lower">A lower triangular matrix of order q with a positive diagonal and rows of unit length.</param>
    /// <param name="t">A destination of exactly q(q − 1)/2 elements that does not overlap the factor.</param>
    /// <exception cref="NumericsArgumentException">The shapes do not match, the matrix is not the factor of a correlation
    /// matrix, or the destination overlaps it.</exception>
    /// <remarks>
    /// A row can miss unit length by 1e-12, or by q × 2⁻⁵¹ if that is larger, which allows for rounding. This method
    /// accepts positive subnormal diagonal entries even though <see cref="Constrain"/> rejects them. An exception
    /// leaves the destination unchanged.
    /// </remarks>
    public static void Unconstrain(ReadOnlyTensorSpan<double> lower, Span<double> t)
    {
        var (order, _) = DenseMatrix.Shape(lower, square: true);
        CheckCount(t.Length, order, nameof(t));
        MatrixOutput.Disjoint(lower, t);
        CheckFactor(lower, order);

        var start = 0;
        for (var i = 1; i < order; i++)
        {
            // The length of the rest of the row, built from the right. Subtracting squares from one would lose it.
            var tail = lower[i, i];
            for (var j = i - 1; j >= 0; j--)
            {
                var entry = lower[i, j];
                var length = double.Hypot(tail, entry);
                var ratio = entry / tail;
                t[start + j] = 2.0 * (double.IsInfinity(ratio)
                    ? Math.CopySign(Math.Log(length + Math.Abs(entry)) - Math.Log(tail), entry)
                    : Math.Asinh(ratio));
                tail = length;
            }

            start += i;
        }
    }

    /// <summary>Writes the factor after the caller has checked the shapes and the overlap.</summary>
    /// <exception cref="ArithmeticException">A coordinate is not finite, or a diagonal entry is too close to zero.
    /// Nothing has been written.</exception>
    internal static void Write(ReadOnlySpan<double> t, in TensorSpan<double> lower)
    {
        var order = (int)lower.Lengths[0];
        var k = 0;
        for (var i = 1; i < order; i++)
        {
            var rest = 1.0;
            for (var j = 0; j < i; j++)
            {
                rest /= Math.Cosh(0.5 * t[k++]);
            }

            // This also rejects NaN.
            if (!(rest >= DoubleConstants.SmallestNormal))
            {
                throw new ArithmeticException(
                    $"The diagonal entry in row {i} of the factor is too close to zero for double precision.");
            }
        }

        k = 0;
        for (var i = 0; i < order; i++)
        {
            var rest = 1.0;
            for (var j = 0; j < i; j++)
            {
                // The partial correlation is tanh(t / 2), and sech(t / 2) is what it leaves of the row's length.
                var half = 0.5 * t[k++];
                lower[i, j] = rest * Math.Tanh(half);
                rest /= Math.Cosh(half);
            }

            lower[i, i] = rest;
            for (var j = i + 1; j < order; j++)
            {
                lower[i, j] = 0.0;
            }
        }
    }

    /// <summary>Checks that a square matrix is the lower Cholesky factor of a correlation matrix.</summary>
    internal static void CheckFactor(in ReadOnlyTensorSpan<double> lower, int order)
    {
        var tolerance = Math.Max(LeastLengthTolerance, order * LengthTolerancePerEntry);
        for (var i = 0; i < order; i++)
        {
            for (var j = i + 1; j < order; j++)
            {
                if (lower[i, j] != 0.0)
                {
                    throw new NumericsArgumentException("Entries above the diagonal must be zero.", nameof(lower));
                }
            }

            var length = lower[i, i];
            if (!(length > 0.0))
            {
                throw new NumericsArgumentException("The diagonal must be positive.", nameof(lower));
            }

            for (var j = i - 1; j >= 0; j--)
            {
                length = double.Hypot(length, lower[i, j]);
            }

            if (!(Math.Abs(length - 1.0) <= tolerance))
            {
                throw new NumericsArgumentException("Each row must have unit length.", nameof(lower));
            }
        }
    }

    private static void CheckCount(int count, int order, string name)
    {
        if (count != (long)order * (order - 1) / 2)
        {
            throw new NumericsArgumentException(
                "Expected one coordinate for each entry below the diagonal of the factor.", name);
        }
    }
}
