// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public static partial class LevenbergMarquardt
{
    /// <inheritdoc cref="MinimizeBounded(ResidualJacobian, ReadOnlySpan{double}, int, ReadOnlySpan{double}, ReadOnlySpan{double}, LevenbergMarquardtOptions, CancellationToken)"/>
    public static LevenbergMarquardtResult MinimizeBounded(ResidualJacobian function, ReadOnlySpan<double> initialPoint,
        int residualCount, ReadOnlySpan<double> lowerBounds, ReadOnlySpan<double> upperBounds) =>
        MinimizeBounded(function, initialPoint, residualCount, lowerBounds, upperBounds, null, CancellationToken.None);

    /// <inheritdoc cref="MinimizeBounded(ResidualJacobian, ReadOnlySpan{double}, int, ReadOnlySpan{double}, ReadOnlySpan{double}, LevenbergMarquardtOptions, CancellationToken)"/>
    public static LevenbergMarquardtResult MinimizeBounded(ResidualJacobian function, ReadOnlySpan<double> initialPoint,
        int residualCount, ReadOnlySpan<double> lowerBounds, ReadOnlySpan<double> upperBounds,
        LevenbergMarquardtOptions? options) =>
        MinimizeBounded(function, initialPoint, residualCount, lowerBounds, upperBounds, options, CancellationToken.None);

    /// <inheritdoc cref="MinimizeBounded(ResidualFunction, ReadOnlySpan{double}, int, ReadOnlySpan{double}, ReadOnlySpan{double}, LevenbergMarquardtOptions, CancellationToken)"/>
    public static LevenbergMarquardtResult MinimizeBounded(ResidualFunction function, ReadOnlySpan<double> initialPoint,
        int residualCount, ReadOnlySpan<double> lowerBounds, ReadOnlySpan<double> upperBounds) =>
        MinimizeBounded(function, initialPoint, residualCount, lowerBounds, upperBounds, null, CancellationToken.None);

    /// <inheritdoc cref="MinimizeBounded(ResidualFunction, ReadOnlySpan{double}, int, ReadOnlySpan{double}, ReadOnlySpan{double}, LevenbergMarquardtOptions, CancellationToken)"/>
    public static LevenbergMarquardtResult MinimizeBounded(ResidualFunction function, ReadOnlySpan<double> initialPoint,
        int residualCount, ReadOnlySpan<double> lowerBounds, ReadOnlySpan<double> upperBounds,
        LevenbergMarquardtOptions? options) =>
        MinimizeBounded(function, initialPoint, residualCount, lowerBounds, upperBounds, options, CancellationToken.None);

    /// <summary>Seeks a local minimum of half the squared residual norm inside a closed box.</summary>
    /// <param name="function">Write all residuals and row-major derivatives, including fixed columns.</param>
    /// <param name="initialPoint">Nonempty finite vector, copied and projected before the first call.</param>
    /// <param name="residualCount">Number of residuals written per call.</param>
    /// <param name="lowerBounds">One lower bound per parameter. Use negative infinity for no lower bound.</param>
    /// <param name="upperBounds">One upper bound per parameter. Use positive infinity for no upper bound.</param>
    /// <param name="options">Stopping tolerances and work limits. Every callback counts toward the limit.</param>
    /// <param name="cancellationToken">Checked before and after callbacks and between trial steps.</param>
    /// <returns>The last accepted feasible point, its residuals, active bounds and stopping diagnostics.</returns>
    /// <remarks>
    /// The solver copies the bounds. Equal finite endpoints fix a parameter. All evaluations stay in the box.
    /// The scaled gradient test ignores directions blocked by a bound. The trust region uses Jacobian column
    /// norms for scaling. A non-finite initial evaluation stops the fit. Non-finite trials shrink the region.
    /// Callback exceptions propagate.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The function is null.</exception>
    /// <exception cref="ArgumentException">Invalid starting point, bound values or vector lengths.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid dimensions, tolerances or work limits.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static LevenbergMarquardtResult MinimizeBounded(ResidualJacobian function, ReadOnlySpan<double> initialPoint,
        int residualCount, ReadOnlySpan<double> lowerBounds, ReadOnlySpan<double> upperBounds,
        LevenbergMarquardtOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(function);
        ParameterBounds.Validate(initialPoint.Length, lowerBounds, upperBounds);
        return Fit(function, null, initialPoint, residualCount, options ?? s_default, lowerBounds, upperBounds,
            cancellationToken);
    }

    /// <summary>Fits residuals inside a closed box using feasible numerical derivatives.</summary>
    /// <param name="function">Write every residual on each call, including difference probes.</param>
    /// <param name="initialPoint">Nonempty finite vector, copied and projected before the first call.</param>
    /// <param name="residualCount">Number of residuals written per call.</param>
    /// <param name="lowerBounds">One lower bound per parameter. Use negative infinity for no lower bound.</param>
    /// <param name="upperBounds">One upper bound per parameter. Use positive infinity for no upper bound.</param>
    /// <param name="options">Stopping tolerances, difference step and work limits. Every callback counts.</param>
    /// <param name="cancellationToken">Checked before and after callbacks and between trial steps.</param>
    /// <remarks>
    /// Difference probes stop at the bounds and skip fixed parameters. If only one side is available
    /// or finite, the difference uses that side and the current point. If neither usable side gives
    /// finite residuals the fit stops with <see cref="SolverStatus.NonFiniteValue"/>.
    /// </remarks>
    /// <inheritdoc cref="MinimizeBounded(ResidualJacobian, ReadOnlySpan{double}, int, ReadOnlySpan{double}, ReadOnlySpan{double}, LevenbergMarquardtOptions, CancellationToken)"/>
    public static LevenbergMarquardtResult MinimizeBounded(ResidualFunction function, ReadOnlySpan<double> initialPoint,
        int residualCount, ReadOnlySpan<double> lowerBounds, ReadOnlySpan<double> upperBounds,
        LevenbergMarquardtOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(function);
        ParameterBounds.Validate(initialPoint.Length, lowerBounds, upperBounds);
        return Fit(null, function, initialPoint, residualCount, options ?? s_default, lowerBounds, upperBounds,
            cancellationToken);
    }

    private ref partial struct Solver
    {
        public readonly ReadOnlyMemory<ActiveBound> ActiveBounds(ReadOnlySpan<double> point)
        {
            if (_lower.IsEmpty)
            {
                return default;
            }

            var active = new ActiveBound[point.Length];
            for (var j = 0; j < point.Length; j++)
            {
                active[j] = _lower[j] == _upper[j] ? ActiveBound.Fixed
                    : point[j] == _lower[j] ? ActiveBound.Lower
                    : point[j] == _upper[j] ? ActiveBound.Upper
                    : ActiveBound.None;
            }

            return active;
        }

        private readonly void ClearColumn(int column, int rows)
        {
            for (var i = 0; i < rows; i++)
            {
                _jacobian[i * _scales.Length + column] = 0;
            }
        }

        // Projection can turn a damped step into an ascent direction when columns are correlated.
        // Compare its model reduction with that of a projected gradient step in the same region.
        // Use the saved QR factors since an analytic trial overwrites the original Jacobian.
        private readonly bool ConstrainStep(ReadOnlySpan<double> point, double norm, double radius,
            ReadOnlySpan<double> r, ReadOnlySpan<int> permutation, ref double length, ref double predicted)
        {
            var n = point.Length;
            var clipped = false;
            for (var k = 0; k < n; k++)
            {
                var j = permutation[k];
                var value = Math.Clamp(_trial[j], _lower[j], _upper[j]);
                if (value != _trial[j])
                {
                    _trial[j] = value;
                    _step[k] = ScaledDifference(value, point[j], _scales[j], norm);
                    clipped = true;
                }
            }

            if (!clipped)
            {
                return false;
            }

            length = DenseMatrix.Norm(_step);
            predicted = Reduction(r, _step);

            // R^T b is the scaled negative gradient. ||R||_F² bounds the curvature in every
            // direction, so a step of at most its reciprocal times the gradient gives descent
            // even when the box truncates different coordinates by different amounts.
            _work.Clear();
            for (var i = 0; i < r.Length / n; i++)
            {
                for (var k = i; k < n; k++)
                {
                    _work[k] += r[i * n + k] * _right[i];
                }
            }

            var factor = Math.Min(1 / PinnedPrimitives.Dot(r, r), radius / DenseMatrix.Norm(_work));
            var candidate = _triangle[..n];
            for (var k = 0; k < n; k++)
            {
                var j = permutation[k];
                var move = _scales[j] == 0 ? 0 : ProductRatio(factor * _work[k], norm, _scales[j]);
                candidate[j] = Math.Clamp(point[j] + move, _lower[j], _upper[j]);
                _work[k] = ScaledDifference(candidate[j], point[j], _scales[j], norm);
            }

            var reduction = Reduction(r, _work);
            if (reduction > predicted)
            {
                candidate.CopyTo(_trial);
                length = DenseMatrix.Norm(_work);
                predicted = reduction;
            }

            return true;
        }

        private static double ScaledDifference(double end, double start, double scale, double norm)
        {
            // Subtract first to preserve small steps. If finite endpoints overflow the
            // difference they have opposite signs, so scaling first cannot cause cancellation.
            var difference = end - start;
            return double.IsFinite(difference)
                ? ProductRatio(difference, scale, norm)
                : ProductRatio(end, scale, norm) - ProductRatio(start, scale, norm);
        }

        // ||b||² - ||b - R z||² without subtracting nearly equal costs.
        private readonly double Reduction(ReadOnlySpan<double> r, ReadOnlySpan<double> step)
        {
            var n = step.Length;
            double reduction = 0;
            for (var i = 0; i < r.Length / n; i++)
            {
                var value = PinnedPrimitives.Dot(r.Slice(i * n + i, n - i), step[i..]);
                reduction += value * (2 * _right[i] - value);
            }

            return reduction;
        }
    }
}
