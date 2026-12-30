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

        // MultiplyVector scales after summing. For tiny designs, lift the input enough to multiply even a
        // subnormal entry by a small response. For large designs, shift down only as far as the sum needs.
        // At exponent 990, fewer than 2^31 entries below 2^991 times inputs below 2 sum to less than 2^1023.
        var inputExponent = designExponent <= -Scaled.SplitExponent
            ? Scaled.SplitExponent : Math.Min(0, 990 - designExponent);
        var inputScale = Math.ScaleB(1, inputExponent);
        var productScale = Math.ScaleB(1, -designExponent - inputExponent);
        cancellationToken.ThrowIfCancellationRequested();
        var x = new double[design.ColumnCount];
        var u = new double[design.RowCount];
        PinnedPrimitives.Multiply(response, Math.ScaleB(1, -responseExponent), u);
        var responseNorm = DenseMatrix.Norm(u);
        if (responseNorm == 0)
        {
            return Finish(0, SparseLeastSquaresStatus.ResidualTolerance, 0, 0);
        }

        // Form Aᵀb before dividing by ‖b‖. Rounding the divisions separately can spoil exact cancellation.
        var v = new double[design.ColumnCount];
        Multiply(u, v, 0, transpose: true);
        var alpha = Normalize(v) / responseNorm;
        if (alpha == 0)
        {
            return Finish(0, SparseLeastSquaresStatus.NormalResidualTolerance, responseNorm, 0);
        }

        PinnedPrimitives.Divide(u, responseNorm, u);
        var w = (double[])v.Clone();
        var rhoBar = alpha;
        var phiBar = responseNorm;
        var designNorm = 0.0;
        for (var iteration = 1; ; iteration++)
        {
            // One Golub–Kahan step. Overwrite the two unit vectors with their successors.
            cancellationToken.ThrowIfCancellationRequested();
            Multiply(v, u, -alpha, transpose: false);
            var beta = Normalize(u);
            designNorm = double.Hypot(designNorm, double.Hypot(alpha, beta));
            cancellationToken.ThrowIfCancellationRequested();
            if (beta != 0)
            {
                Multiply(u, v, -beta, transpose: true);
                alpha = Normalize(v);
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
            var xNorm = DenseMatrix.CheckResult(DenseMatrix.Norm(x));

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

        // Only the sparse dot products need the extra shift. Restore the input before the next recurrence
        // so the step direction and accumulated coefficients never carry this factor.
        void Multiply(Span<double> input, Span<double> output, double previous, bool transpose)
        {
            if (inputScale != 1)
            {
                PinnedPrimitives.Multiply(input, inputScale, input);
            }

            Matrix.MultiplyVector(design, input, output, productScale, previous, transpose);
            if (inputScale != 1)
            {
                PinnedPrimitives.Divide(input, inputScale, input);
            }
        }

        SparseLeastSquaresResult Finish(int iterations, SparseLeastSquaresStatus status, double residual, double factor)
        {
            var shift = responseExponent - designExponent;
            if (shift != 0)
            {
                for (var i = 0; i < x.Length; i++)
                {
                    x[i] = DenseMatrix.CheckResult(Math.ScaleB(x[i], shift));
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            // Multiplying in the scaled units can underflow even when the final normal residual is near one.
            var r = new Scaled(residual, responseExponent).Normalize();
            var a = new Scaled(Math.Abs(factor), designExponent).Normalize();
            return new(x, iterations, status, r.Restore(), Math.ScaleB(a.Value * r.Value, a.Exponent + r.Exponent));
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

    private static double Normalize(Span<double> vector)
    {
        var norm = DenseMatrix.CheckResult(DenseMatrix.Norm(vector));
        if (norm != 0)
        {
            PinnedPrimitives.Divide(vector, norm, vector);
        }

        return norm;
    }
}
