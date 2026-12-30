// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Regression;

/// <summary>How much the error of each observation varies, and how the errors of two observations vary together.</summary>
/// <remarks>
/// <para>
/// Row i and column i of the matrix belong to row i of the design. <b>The rows are matched only by their position.</b> A
/// design does not name its rows, so a fit can check their number but not their order. If the matrix has the same rows in
/// another order, the fit succeeds and its numbers are wrong. If you sort the data or leave out a row, do the same with the
/// rows and the columns of the matrix.
/// </para>
/// <para>
/// The matrix must be positive definite, which means that every weighted sum of the errors varies. It must also not be too
/// close to a matrix that is not. To check that, divide each row and each column by the standard deviation of its error, so
/// that units do not matter. If the reciprocal condition number of the result, as
/// <see cref="CholeskyFactorization.EstimateReciprocalConditionNumber"/> estimates it, is below 1e-10, the matrix is refused.
/// Closer to a singular matrix, rounding can change the coefficients by a noticeable part of their standard errors. Nothing is
/// added to the matrix to make it pass.
/// </para>
/// <para>
/// The instance keeps a factor of the matrix and no reference to it. So several fits can share one instance, and the matrix
/// is factored only once. For n rows a full matrix needs 8n² bytes to keep and about twice that while it is read. The time
/// grows with n³. A diagonal needs only n numbers.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
/// using Axiotypic.Numerics.LinearAlgebra;
/// using Axiotypic.Statistics.Regression;
///
/// // The first two errors have a correlation of 2 / sqrt(4 × 5), or about 0.45. The third is independent.
/// var matrix = new NumericMatrix&lt;double&gt;([[4d, 2, 0], [2, 5, 0], [0, 0, 1]]);
/// var correlated = ObservationCovariance.Full(matrix.AsReadOnlyTensorSpan());
/// var independent = ObservationCovariance.Diagonal([4d, 5, 1]);
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Numerics.LinearAlgebra
/// open Axiotypic.Statistics.Regression
///
/// let matrix = NumericMatrix [| [| 4.; 2.; 0. |]; [| 2.; 5.; 0. |]; [| 0.; 0.; 1. |] |]
/// let view = matrix.AsReadOnlyTensorSpan()
/// let correlated = ObservationCovariance.Full &amp;view
/// let independent = ObservationCovariance.Diagonal(ReadOnlySpan [| 4.; 5.; 1. |])
/// </code>
/// </example>
public sealed class ObservationCovariance
{
    // See the remarks on the class.
    private const double SmallestReciprocalCondition = 1e-10;

    // The standard deviations of the errors, divided by 2^Exponent. The largest is in [1, 2).
    private readonly double[] _deviations;

    // The factor of the correlations, or null if the errors are independent.
    private readonly CholeskyFactorization? _factor;

    private ObservationCovariance(double[] variances, CholeskyFactorization? factor)
    {
        _factor = factor;
        _deviations = Array.ConvertAll(variances, Math.Sqrt);
        Exponent = Math.ILogB(TensorPrimitives.Max<double>(_deviations));
        PinnedPrimitives.ScaleB(_deviations, -Exponent, _deviations);
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        foreach (var variance in variances)
        {
            sum.Add(Math.Log(variance));
        }

        LogDeterminant = sum.GetSum() + (factor?.LogDeterminant() ?? 0);
    }

    /// <summary>Gets the number of observations.</summary>
    public int RowCount => _deviations.Length;

    /// <summary>Gets the power of two that <see cref="Whiten"/> leaves out.</summary>
    internal int Exponent { get; }

    /// <summary>Gets the natural logarithm of the determinant of the matrix.</summary>
    internal double LogDeterminant { get; }

    /// <summary>Gets the standard deviations of the errors, divided by two to the power of <see cref="Exponent"/>.</summary>
    internal ReadOnlySpan<double> Deviations => _deviations;

    /// <summary>Reads the covariance matrix of the errors.</summary>
    /// <param name="matrix">
    /// A square matrix with a row and a column for each observation, in the order of the design. Entry [i, i] is the variance
    /// of error i, and entry [i, j] is the covariance of errors i and j.
    /// </param>
    /// <remarks>
    /// Both triangles are read and must agree exactly. If rounding can make them differ, choose one with
    /// <see cref="Full(in ReadOnlyTensorSpan{double}, Triangle)"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The matrix is empty, not square, not symmetric or not positive definite, has an entry that is not finite, or is too
    /// close to a singular matrix.
    /// </exception>
    public static ObservationCovariance Full(in ReadOnlyTensorSpan<double> matrix)
    {
        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        var values = DenseMatrix.Copy(matrix, n, n);
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < i; j++)
            {
                if (values[i * n + j] != values[j * n + i])
                {
                    throw new ArgumentException($"The matrix must be symmetric, but [{i}, {j}] and [{j}, {i}] differ.",
                        nameof(matrix));
                }
            }
        }

        return Create(values, n, nameof(matrix));
    }

    /// <summary>Reads the covariance matrix of the errors from one of its triangles.</summary>
    /// <param name="matrix">The matrix that holds the triangle. The other triangle is not read.</param>
    /// <param name="triangle">The triangle to read. It includes the diagonal.</param>
    /// <exception cref="ArgumentException">
    /// The matrix is empty or not square, or an entry of the triangle is not finite. Or the symmetric matrix is not positive
    /// definite or is too close to a singular one.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="triangle"/> is not a named value.</exception>
    public static ObservationCovariance Full(in ReadOnlyTensorSpan<double> matrix, Triangle triangle)
    {
        DenseMatrix.CheckTriangle(triangle);
        var (n, _) = DenseMatrix.Shape(matrix, square: true);
        return Create(DenseMatrix.CopyTriangle(matrix, n, triangle), n, nameof(matrix));
    }

    /// <summary>Copies the variances of independent errors.</summary>
    /// <param name="variances">One positive finite variance for each observation, in the order of the design.</param>
    /// <remarks>
    /// With <see cref="CovarianceScale.Estimated"/>, this is weighted least squares, and each precision of
    /// <see cref="Modeling.ObservationWeights"/> is the reciprocal of a variance.
    /// </remarks>
    /// <exception cref="ArgumentException">There are no variances, or one is not positive and finite.</exception>
    public static ObservationCovariance Diagonal(ReadOnlySpan<double> variances)
    {
        if (variances.IsEmpty)
        {
            throw new ArgumentException("Supply one variance per observation.", nameof(variances));
        }

        CheckVariances(variances, 1, nameof(variances));
        return new ObservationCovariance(variances.ToArray(), null);
    }

    /// <summary>Turns errors with this covariance into independent ones of equal variance.</summary>
    /// <remarks>
    /// For the covariance D L Lᵀ D, where D holds the standard deviations and L Lᵀ the correlations, this multiplies by
    /// L⁻¹ D⁻¹. It leaves out the factor 2^-<see cref="Exponent"/>, which could overflow.
    /// </remarks>
    /// <param name="values">A matrix by rows, with one row for each observation. The result replaces it.</param>
    internal void Whiten(double[] values)
    {
        var n = RowCount;
        var columns = values.Length / n;
        for (var i = 0; i < n; i++)
        {
            foreach (ref var value in values.AsSpan(i * columns, columns))
            {
                value /= _deviations[i];
            }
        }

        // The factor refuses values that are not finite, and the caller has a better error for them.
        if (_factor is null || !VectorKernels.AllFinite(values))
        {
            return;
        }

        if (columns == 1)
        {
            _factor.SolveLower(values, values);
        }
        else
        {
            _factor.SolveLowerMany(new ReadOnlyTensorSpan<double>(values, [n, columns]),
                new TensorSpan<double>(values, [n, columns]));
        }
    }

    // Takes ownership of the values, which are finite and symmetric.
    private static ObservationCovariance Create(double[] values, int n, string parameter)
    {
        CheckVariances(values, n + 1, parameter);
        var variances = new double[n];
        var roots = new double[n];
        var exponents = new int[n];
        for (var i = 0; i < n; i++)
        {
            variances[i] = values[i * (n + 1)];
            exponents[i] = Math.ILogB(Math.Sqrt(variances[i]));
            roots[i] = Math.ScaleB(Math.Sqrt(variances[i]), -exponents[i]);
        }

        // Divide by the powers of two first, which is exact. The product of two small standard deviations can lose digits.
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                ref var value = ref values[i * n + j];
                value = i == j ? 1 : Math.ScaleB(value, -exponents[i] - exponents[j]) / (roots[i] * roots[j]);
            }
        }

        // An entry can overflow only if it is far larger than the variances allow.
        if (!VectorKernels.AllFinite(values) ||
            !CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(values, [n, n]), Triangle.Lower, out var factor))
        {
            throw new ArgumentException("The covariance matrix must be positive definite. The variances and covariances " +
                "that it gives cannot all hold for the same errors, or one error is an exact combination of others.", parameter);
        }

        var condition = factor.EstimateReciprocalConditionNumber();
        if (!(condition >= SmallestReciprocalCondition))
        {
            var reason = string.Create(CultureInfo.InvariantCulture,
                $"about {condition:G2}, and the smallest allowed is {SmallestReciprocalCondition:G2}");
            throw new ArgumentException("The covariance matrix is too close to a singular one. The reciprocal condition number " +
                $"of its correlations is {reason}. Some combination of the errors has almost no variance.", parameter);
        }

        return new ObservationCovariance(variances, factor);
    }

    private static void CheckVariances(ReadOnlySpan<double> values, int stride, string parameter)
    {
        for (var i = 0; i * stride < values.Length; i++)
        {
            if (!(values[i * stride] > 0) || !double.IsFinite(values[i * stride]))
            {
                throw new ArgumentException($"The variance of observation {i} must be positive and finite.", parameter);
            }
        }
    }
}
