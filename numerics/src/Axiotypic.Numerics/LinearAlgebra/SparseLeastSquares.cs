// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>Iterative least squares for a sparse design, using LSQR.</summary>
/// <remarks>
/// See <see href="https://doi.org/10.1145/355984.355989">Paige and Saunders (1982)</see>.
/// The solver starts at zero. In exact arithmetic, convergence to a least-squares solution gives the shortest
/// such solution even for a wide or rank-deficient design. Rounding and early stopping can change the result.
/// The solver neither determines the rank nor applies a singular value cutoff.
/// </remarks>
public static class SparseLeastSquares
{
    /// <summary>Seeks coefficients x that minimize the Euclidean length of r = b − Ax.</summary>
    /// <param name="design">Nonempty finite matrix A, including any constant column.</param>
    /// <param name="response">Finite vector b with one entry per row. The solver copies it.</param>
    /// <param name="designTolerance">Nonnegative finite relative error allowed in A.</param>
    /// <param name="responseTolerance">Nonnegative finite relative error allowed in b.</param>
    /// <param name="maxIterations">Positive limit on completed iterations.</param>
    /// <param name="cancellationToken">Checked before work, between sparse products and before returning.</param>
    /// <returns>The final iterate and diagnostics. Check <see cref="SparseLeastSquaresResult.Status"/>.</returns>
    /// <remarks>
    /// With α and β the design and response tolerances, stop when ‖r‖ ≤ α ‖A‖ ‖x‖ + β ‖b‖ or
    /// ‖Aᵀr‖ ≤ α ‖A‖ ‖r‖. LSQR estimates the Frobenius norm of A and both residual norms from its recurrence.
    /// The estimates can differ from norms recomputed from the returned coefficients and can overflow to infinity.
    /// No design transpose or normal equations are formed.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="design"/> is null.</exception>
    /// <exception cref="NumericsArgumentException">The design is empty, a column vector is too long for an array,
    /// the response length is wrong or an input entry is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A tolerance or the iteration limit is invalid.</exception>
    /// <exception cref="OverflowException">An intermediate vector, its norm or a coefficient overflows.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static SparseLeastSquaresResult Solve(SparseMatrix<double> design, ReadOnlySpan<double> response,
        double designTolerance = 1e-10, double responseTolerance = 1e-10, int maxIterations = 1000,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxIterations);
        ValidateTolerance(designTolerance, nameof(designTolerance));
        ValidateTolerance(responseTolerance, nameof(responseTolerance));
        if (design.RowCount == 0 || design.ColumnCount == 0 || design.ColumnCount > Array.MaxLength)
        {
            throw new NumericsArgumentException("Supply a nonempty design with a valid column count.", nameof(design));
        }

        if (response.Length != design.RowCount)
        {
            throw new NumericsArgumentException("Expected one response per row.", nameof(response));
        }

        cancellationToken.ThrowIfCancellationRequested();
        // Keep the rotation and stopping tests in comparable units even when A and b have very different scales.
        // Scale the products, so no second copy of the matrix is needed.
        var designExponent = Exponent(design.Values, nameof(design));
        var responseExponent = Exponent(response, nameof(response));
        var scale = Math.ScaleB(1, -designExponent);
        // MultiplyVector scales after summing. For extreme entries, also shift all working vectors by half the
        // exponent range so that even the unscaled dot products have room to accumulate.
        var vectorExponent = -(designExponent / Scaled.SplitExponent) * Scaled.SplitExponent;
        var vectorScale = Math.ScaleB(1, vectorExponent);
        cancellationToken.ThrowIfCancellationRequested();
        var x = new double[design.ColumnCount];
        var u = new double[design.RowCount];
        PinnedPrimitives.Multiply(response, Math.ScaleB(1, -responseExponent), u);
        var responseNorm = DenseMatrix.Norm(u);
        if (responseNorm == 0)
        {
            return Finish(0, SparseLeastSquaresStatus.ResidualTolerance, 0, 0);
        }

        PinnedPrimitives.Divide(u, responseNorm / vectorScale, u);
        var v = new double[design.ColumnCount];
        Matrix.MultiplyVector(design, u, v, scale, 0, transpose: true);
        var alpha = Normalize(v, vectorScale);
        if (alpha == 0)
        {
            return Finish(0, SparseLeastSquaresStatus.NormalResidualTolerance, responseNorm, 0);
        }

        var w = (double[])v.Clone();
        var rhoBar = alpha;
        var phiBar = responseNorm;
        var designNorm = 0.0;
        for (var iteration = 1; ; iteration++)
        {
            // One Golub–Kahan step. Overwrite the two unit vectors with their successors.
            cancellationToken.ThrowIfCancellationRequested();
            Matrix.MultiplyVector(design, v, u, scale, -alpha);
            var beta = Normalize(u, vectorScale);
            designNorm = double.Hypot(designNorm, double.Hypot(alpha, beta));
            cancellationToken.ThrowIfCancellationRequested();
            if (beta != 0)
            {
                Matrix.MultiplyVector(design, u, v, scale, -beta, transpose: true);
                alpha = Normalize(v, vectorScale);
            }
            else
            {
                alpha = 0;
            }

            // Rotate away the new subdiagonal entry. The transformed right side has one trailing entry, phiBar.
            var rho = double.Hypot(rhoBar, beta);
            var cosine = rhoBar / rho;
            var sine = beta / rho;
            var phi = cosine * phiBar;
            phiBar *= sine;
            rhoBar = -cosine * alpha;
            PinnedPrimitives.FusedMultiplyAdd(w, phi / rho, x, x);
            var xNorm = DenseMatrix.CheckResult(DenseMatrix.Norm(x) / vectorScale);

            // The normal residual estimate is |rhoBar| * phiBar. Cancel phiBar before testing for orthogonality.
            if (phiBar <= designTolerance * designNorm * xNorm + responseTolerance * responseNorm)
            {
                return Finish(iteration, SparseLeastSquaresStatus.ResidualTolerance, phiBar, rhoBar);
            }

            if (Math.Abs(rhoBar) <= designTolerance * designNorm)
            {
                return Finish(iteration, SparseLeastSquaresStatus.NormalResidualTolerance, phiBar, rhoBar);
            }

            if (iteration == maxIterations)
            {
                return Finish(iteration, SparseLeastSquaresStatus.IterationLimit, phiBar, rhoBar);
            }

            PinnedPrimitives.FusedMultiplyAdd(w, -sine * alpha / rho, v, w);
        }

        SparseLeastSquaresResult Finish(int iterations, SparseLeastSquaresStatus status, double residual, double factor)
        {
            var shift = responseExponent - designExponent - vectorExponent;
            if (shift != 0)
            {
                for (var i = 0; i < x.Length; i++)
                {
                    x[i] = DenseMatrix.CheckResult(Math.ScaleB(x[i], shift));
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new(x, iterations, status, Math.ScaleB(residual, responseExponent),
                Math.ScaleB(Math.Abs(factor) * residual, designExponent + responseExponent));
        }
    }

    private static void ValidateTolerance(double tolerance, string name)
    {
        if (!double.IsFinite(tolerance) || tolerance < 0)
        {
            throw new ArgumentOutOfRangeException(name, "Supply a finite, nonnegative tolerance.");
        }
    }

    private static int Exponent(ReadOnlySpan<double> values, string name)
    {
        var largest = VectorKernels.MaxAbs(values);
        if (!double.IsFinite(largest))
        {
            throw new NumericsArgumentException("All entries must be finite.", name);
        }

        // The inverse power of two must itself fit in a double, even for subnormal input.
        return largest == 0 ? 0 : Math.Max(-1023, Math.ILogB(largest));
    }

    private static double Normalize(Span<double> vector, double vectorScale)
    {
        var norm = DenseMatrix.CheckResult(DenseMatrix.Norm(vector) / vectorScale);
        if (norm != 0)
        {
            PinnedPrimitives.Divide(vector, norm, vector);
        }

        return norm;
    }
}
