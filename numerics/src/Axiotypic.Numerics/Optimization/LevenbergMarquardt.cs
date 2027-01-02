// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics.Optimization;

/// <summary>Nonlinear least squares with adaptive Levenberg–Marquardt damping and optional parameter bounds.</summary>
/// <remarks>Based on <see href="https://doi.org/10.1007/bfb0067700">Moré (1978), Algorithm 7.1</see>.</remarks>
public static partial class LevenbergMarquardt
{
    private static readonly LevenbergMarquardtOptions s_default = new();

    /// <summary>Seeks a local minimum of half the sum of squared residuals using an analytic Jacobian.</summary>
    /// <param name="function">Deterministic callback that fills both destination spans on every call.</param>
    /// <param name="initialPoint">Nonempty, finite starting vector. The fit takes its own copy.</param>
    /// <param name="residualCount">Number of residuals returned by the callback.</param>
    /// <param name="options">Optional stopping tolerances and work limits.</param>
    /// <returns>The last accepted point and its residuals. Inspect <see cref="LevenbergMarquardtResult.Status"/>.</returns>
    /// <remarks>
    /// Jacobian column norms scale the trust region. A pivoted QR factorization and orthogonal updates
    /// solve the damped linearized problem. Dependent columns may give non-unique parameter estimates.
    /// A parameter whose derivatives are zero at every step keeps its starting value.
    /// Non-finite trial evaluations shrink the region. Callback exceptions propagate.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The function is null.</exception>
    /// <exception cref="ArgumentException">The starting vector is empty or non-finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, tolerances or work limits are invalid.</exception>
#pragma warning disable RS0027 // The token overload requires all five arguments, so existing calls keep their binding.
    public static LevenbergMarquardtResult Minimize(ResidualJacobian function, ReadOnlySpan<double> initialPoint,
        int residualCount, LevenbergMarquardtOptions? options = null)
#pragma warning restore RS0027
    {
        ArgumentNullException.ThrowIfNull(function);
        return Fit(function, null, initialPoint, residualCount, options ?? s_default);
    }

    /// <summary>Seeks a local minimum using an analytic Jacobian and lets the caller cancel the fit.</summary>
    /// <param name="function">Deterministic callback that fills both destination spans on every call.</param>
    /// <param name="initialPoint">Nonempty, finite starting vector. The fit takes its own copy.</param>
    /// <param name="residualCount">Number of residuals returned by the callback.</param>
    /// <param name="options">Stopping tolerances and work limits, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked before and after callbacks and between trial steps.</param>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <inheritdoc cref="Minimize(ResidualJacobian, ReadOnlySpan{double}, int, LevenbergMarquardtOptions)"/>
    public static LevenbergMarquardtResult Minimize(ResidualJacobian function, ReadOnlySpan<double> initialPoint,
        int residualCount, LevenbergMarquardtOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(function);
        return Fit(function, null, initialPoint, residualCount, options ?? s_default,
            cancellationToken: cancellationToken);
    }

    /// <summary>Seeks a local minimum of half the sum of squared residuals using numerical derivatives.</summary>
    /// <param name="function">Deterministic callback that fills the residual span on every call.</param>
    /// <param name="initialPoint">Nonempty, finite starting vector. The fit takes its own copy.</param>
    /// <param name="residualCount">Number of residuals returned by the callback.</param>
    /// <param name="options">Optional stopping tolerances, difference step and work limits.</param>
    /// <remarks>
    /// Central differences normally use two extra evaluations per parameter at each linearization.
    /// If a small relative perturbation leaves every residual unchanged, the solver may retry
    /// at the absolute difference step. If only one side gives finite residuals, the derivative
    /// uses that side and the current point. Callback exceptions propagate.
    /// </remarks>
    /// <inheritdoc cref="Minimize(ResidualJacobian, ReadOnlySpan{double}, int, LevenbergMarquardtOptions)"/>
#pragma warning disable RS0027 // The token overload requires all five arguments, so existing calls keep their binding.
    public static LevenbergMarquardtResult Minimize(ResidualFunction function, ReadOnlySpan<double> initialPoint,
        int residualCount, LevenbergMarquardtOptions? options = null)
#pragma warning restore RS0027
    {
        ArgumentNullException.ThrowIfNull(function);
        return Fit(null, function, initialPoint, residualCount, options ?? s_default);
    }

    /// <summary>Seeks a local minimum using numerical derivatives and lets the caller cancel the fit.</summary>
    /// <param name="function">Deterministic callback that fills the residual span on every call.</param>
    /// <param name="initialPoint">Nonempty, finite starting vector. The fit takes its own copy.</param>
    /// <param name="residualCount">Number of residuals returned by the callback.</param>
    /// <param name="options">Stopping tolerances, difference step and work limits, or null for the defaults.</param>
    /// <param name="cancellationToken">
    /// Checked before and after callbacks, including difference probes, and between trial steps.
    /// </param>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <inheritdoc cref="Minimize(ResidualFunction, ReadOnlySpan{double}, int, LevenbergMarquardtOptions)"/>
    public static LevenbergMarquardtResult Minimize(ResidualFunction function, ReadOnlySpan<double> initialPoint,
        int residualCount, LevenbergMarquardtOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(function);
        return Fit(null, function, initialPoint, residualCount, options ?? s_default,
            cancellationToken: cancellationToken);
    }

    private static LevenbergMarquardtResult Fit(ResidualJacobian? analytic, ResidualFunction? numerical,
        ReadOnlySpan<double> initialPoint, int residualCount, LevenbergMarquardtOptions options,
        ReadOnlySpan<double> lowerBounds = default, ReadOnlySpan<double> upperBounds = default,
        CancellationToken cancellationToken = default)
    {
        if (initialPoint.IsEmpty || !VectorKernels.AllFinite(initialPoint))
        {
            throw new ArgumentException("Supply at least one parameter and only finite values.", nameof(initialPoint));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(residualCount);
        if (!Valid(options.GradientTolerance) || !Valid(options.FunctionTolerance) || !Valid(options.StepTolerance)
            || (options.GradientTolerance == 0 && options.FunctionTolerance == 0 && options.StepTolerance == 0)
            || !Valid(options.DifferenceStep) || options.DifferenceStep == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options),
                "Use finite non-negative tolerances, at least one positive tolerance and a positive difference step.");
        }

        if (options.MaxIterations <= 0 || options.MaxEvaluations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Iteration and evaluation limits must be positive.");
        }

        var m = residualCount;
        var n = initialPoint.Length;
        var matrices = (long)m * n + (long)n * n;
        var vectors = 6L * n + 2L * m + 2L * lowerBounds.Length;
        if (matrices > Array.MaxLength - vectors)
        {
            throw new ArgumentOutOfRangeException(nameof(residualCount), "The requested workspace is too large.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var point = initialPoint.ToArray();
        var residuals = new double[m];
        using var buffer = new PooledBuffer<double>((int)(matrices + vectors));
        var solver = new Solver(analytic, numerical, options, m, n, buffer.Values,
            lowerBounds, upperBounds, cancellationToken);
        var status = solver.Run(point, residuals);
        return new(point, residuals, DenseMatrix.Norm(residuals), solver.Iterations, solver.Evaluations, status,
            solver.ActiveBounds(point));

        static bool Valid(double tolerance) => double.IsFinite(tolerance) && tolerance >= 0;
    }

    private ref partial struct Solver
    {
        private readonly ResidualJacobian? _analytic;
        private readonly ResidualFunction? _numerical;
        private readonly LevenbergMarquardtOptions _options;
        private readonly Span<double> _jacobian;
        private readonly Span<double> _triangle;
        private readonly Span<double> _scales;
        private readonly Span<double> _sizes;
        private readonly Span<double> _step;
        private readonly Span<double> _work;
        private readonly Span<double> _trial;
        private readonly Span<double> _right;
        private readonly Span<double> _values;
        private readonly Span<double> _scratch;
        private readonly ReadOnlySpan<double> _lower;
        private readonly ReadOnlySpan<double> _upper;
        private readonly CancellationToken _cancellationToken;

        public Solver(ResidualJacobian? analytic, ResidualFunction? numerical, LevenbergMarquardtOptions options,
            int m, int n, Span<double> storage, ReadOnlySpan<double> lower, ReadOnlySpan<double> upper,
            CancellationToken cancellationToken)
        {
            _analytic = analytic;
            _numerical = numerical;
            _options = options;
            _jacobian = storage[..(m * n)];
            storage = storage[_jacobian.Length..];
            _triangle = storage[..(n * n)];
            storage = storage[_triangle.Length..];
            _scales = storage[..n];
            _scales.Clear();
            _step = storage.Slice(n, n);
            _work = storage.Slice(2 * n, n);
            _trial = storage.Slice(3 * n, n);
            _right = storage.Slice(4 * n, n);
            _sizes = storage.Slice(5 * n, n);
            _sizes.Clear();
            _values = storage.Slice(6 * n, m);
            _scratch = storage.Slice(6 * n + m, m);
            // Callback code may reuse the caller's arrays. Keep the validated bounds for the entire fit.
            storage = storage[(6 * n + 2 * m)..];
            lower.CopyTo(storage);
            upper.CopyTo(storage[lower.Length..]);
            _lower = storage[..lower.Length];
            _upper = storage[lower.Length..];
            _cancellationToken = cancellationToken;
        }

        public int Iterations { get; private set; }
        public int Evaluations { get; private set; }

        public SolverStatus Run(Span<double> point, Span<double> residuals)
        {
            for (var j = 0; j < _lower.Length; j++)
            {
                point[j] = Math.Clamp(point[j], _lower[j], _upper[j]);
            }

            if (!Evaluate(point, residuals))
            {
                return SolverStatus.NonFiniteValue;
            }

            var norm = DenseMatrix.Norm(residuals);
            if (!double.IsFinite(norm))
            {
                return SolverStatus.NonFiniteValue;
            }

            double radius = 0;
            var pendingConvergence = false;
            while (norm > 0)
            {
                if (_numerical is not null)
                {
                    var status = Differentiate(point, residuals);
                    if (status != SolverStatus.Converged)
                    {
                        return status;
                    }
                }

                // The linearized model uses residuals of unit norm. Its trust radius
                // and step are in units of ||r||, independent of the scale of the loss.
                // A zero scale excludes a blocked parameter or one whose column has always
                // been zero. An arbitrary positive scale would mix parameter and residual units.
                PinnedPrimitives.Divide(residuals, -norm, _scratch);
                var (cosine, blocked, released) = ScaleColumns(point, _scratch);
                if (cosine <= _options.GradientTolerance || (pendingConvergence && !released))
                {
                    return SolverStatus.Converged;
                }

                if (pendingConvergence)
                {
                    // The previous radius reflects a nearly stationary face. Give the newly
                    // free columns the same initial room as at a zero start in scaled units.
                    radius = Math.Max(radius, 1);
                    pendingConvergence = false;
                }

                if (Iterations == _options.MaxIterations)
                {
                    return SolverStatus.IterationLimit;
                }

                if (Evaluations == _options.MaxEvaluations)
                {
                    return SolverStatus.EvaluationLimit;
                }

                for (var i = 0; i < point.Length; i++)
                {
                    _work[i] = ProductRatio(point[i], _scales[i], norm);
                }

                var size = DenseMatrix.Norm(_work);
                if (Iterations == 0)
                {
                    // Start near the scaled parameter norm. A zero start has no
                    // characteristic size, and tiny starts need room to grow.
                    radius = size == 0 ? 1 : Math.Max(0.01, size);
                }

                var matrix = new ReadOnlyTensorSpan<double>(_jacobian, [residuals.Length, point.Length]);
                var qr = QrFactorization.Create(matrix, pivotColumns: true);
                qr.ApplyQ(_scratch, _scratch, transpose: true);
                _right.Clear();
                _scratch[..Math.Min(point.Length, residuals.Length)].CopyTo(_right);
                var r = qr.CopyR();
                var rejection = SolverStatus.Stagnation;
                while (true)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    if (Evaluations == _options.MaxEvaluations)
                    {
                        return SolverStatus.EvaluationLimit;
                    }

                    var length = ComputeStep(r, _right, radius, _triangle, _step, _work, out var predicted);
                    if (!double.IsFinite(length) || !double.IsFinite(predicted))
                    {
                        return rejection;
                    }

                    for (var k = 0; k < point.Length; k++)
                    {
                        var j = qr.ColumnPermutation[k];
                        _trial[j] = _scales[j] == 0 ? point[j] : point[j] + ProductRatio(_step[k], norm, _scales[j]);
                    }

                    var clipped = !_lower.IsEmpty &&
                        ConstrainStep(point, norm, radius, r, qr.ColumnPermutation, ref length, ref predicted);
                    var tiny = _options.StepTolerance > 0 && length <= _options.StepTolerance * size;
                    if (_trial.SequenceEqual(point) || length == 0)
                    {
                        return !clipped && tiny && rejection != SolverStatus.NonFiniteValue
                            ? SolverStatus.Converged : rejection;
                    }

                    var next = VectorKernels.AllFinite(_trial) && Evaluate(_trial, _values)
                        ? DenseMatrix.Norm(_values)
                        : double.NaN;
                    if (!double.IsFinite(next))
                    {
                        rejection = SolverStatus.NonFiniteValue;
                        radius = 0.1 * length;
                        continue;
                    }

                    rejection = SolverStatus.Stagnation;
                    var relative = next / norm;
                    var actual = (1 - relative) * (1 + relative);
                    var gain = predicted > 0 ? actual / predicted : 0;
                    var accepted = gain >= 1e-4;
                    if (accepted)
                    {
                        _trial.CopyTo(point);
                        _values.CopyTo(residuals);
                        Iterations++;
                    }

                    // Clipping can make a step arbitrarily small while other coordinates still need work.
                    if (!clipped && (tiny || (_options.FunctionTolerance > 0 && predicted <= _options.FunctionTolerance &&
                        Math.Abs(actual) <= _options.FunctionTolerance && gain <= 2)))
                    {
                        // A small accepted step can reverse the gradient at a bound. Check those
                        // directions in the new linearization before accepting this stopping test.
                        if (!blocked || !accepted)
                        {
                            return SolverStatus.Converged;
                        }

                        pendingConvergence = true;
                    }

                    if (gain < 0.25)
                    {
                        var factor = actual < 0 ? Math.Max(0.1, 0.5 * predicted / (predicted - actual)) : 0.5;
                        radius = factor * length;
                    }
                    else if (gain > 0.75)
                    {
                        radius = 2 * length;
                    }

                    if (accepted)
                    {
                        radius /= relative;
                        norm = next;
                        break;
                    }
                }
            }

            return SolverStatus.Converged;
        }

        private bool Evaluate(ReadOnlySpan<double> point, Span<double> residuals)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            residuals.Fill(double.NaN);
            Evaluations++;
            if (_analytic is not null)
            {
                _jacobian.Fill(double.NaN);
                _analytic(point, residuals, _jacobian);
                _cancellationToken.ThrowIfCancellationRequested();
                return VectorKernels.AllFinite(residuals) && VectorKernels.AllFinite(_jacobian);
            }

            _numerical!(point, residuals);
            _cancellationToken.ThrowIfCancellationRequested();
            return VectorKernels.AllFinite(residuals);
        }

        private SolverStatus Differentiate(ReadOnlySpan<double> point, ReadOnlySpan<double> residuals)
        {
            point.CopyTo(_trial);
            for (var j = 0; j < point.Length; j++)
            {
                if (!_lower.IsEmpty && _lower[j] == _upper[j])
                {
                    ClearColumn(j, residuals.Length);
                    continue;
                }

                var x = point[j];
                var size = Math.Abs(x);
                var step = _options.DifferenceStep;
                if (size < 1e-8 * _sizes[j])
                {
                    // After cancellation, a relative probe may measure only rounding error. Keep the earlier
                    // scale but limit the step so a coarse probe is less likely to skip a small solution.
                    size = _sizes[j];
                    step = Math.Min(step, LevenbergMarquardtOptions.DefaultDifferenceStep);
                }
                else
                {
                    _sizes[j] = size;
                }

                var scale = size == 0 ? 1 : size;
                var status = DifferenceColumn(j, x, scale, step, residuals, out var flat);
                if (status != SolverStatus.Converged)
                {
                    return status;
                }

                // At very small parameter values, relative perturbations may be
                // invisible in the residuals. Retry once at the step used at zero.
                if (flat && Math.Abs(x) < _options.DifferenceStep && scale * step < _options.DifferenceStep)
                {
                    status = DifferenceColumn(j, x, 1, _options.DifferenceStep, residuals, out _);
                    if (status == SolverStatus.EvaluationLimit)
                    {
                        return status;
                    }
                }

                _trial[j] = x;
            }

            return VectorKernels.AllFinite(_jacobian) ? SolverStatus.Converged : SolverStatus.NonFiniteValue;
        }

        private SolverStatus DifferenceColumn(int column, double x, double scale, double step,
            ReadOnlySpan<double> residuals, out bool flat)
        {
            flat = false;

            // The offset alone can overflow even when the probe lies in range.
            var left = Math.FusedMultiplyAdd(-scale, step, x);
            var right = Math.FusedMultiplyAdd(scale, step, x);
            if (left == x)
            {
                left = Math.BitDecrement(x);
            }

            if (right == x)
            {
                right = Math.BitIncrement(x);
            }

            var oneSided = false;
            var opposite = x;
            if (!_lower.IsEmpty && (left < _lower[column] || right > _upper[column]))
            {
                left = Math.Max(left, _lower[column]);
                right = Math.Min(right, _upper[column]);
                // A clipped secant estimates the slope away from x and can reverse its sign
                // near a bound. Use two probes on the roomier side for a quadratic estimate.
                var far = right - x >= x - left ? right : left;
                var near = x + 0.5 * (far - x);
                if (double.IsFinite(near) && near != far && near != x)
                {
                    opposite = far == left ? right : left;
                    left = near;
                    right = far;
                    oneSided = true;
                }
            }

            if (Evaluations == _options.MaxEvaluations)
            {
                return SolverStatus.EvaluationLimit;
            }

            _trial[column] = left;
            var first = left != x && double.IsFinite(left) && Evaluate(_trial, _scratch);
            if (Evaluations == _options.MaxEvaluations && right != x && double.IsFinite(right))
            {
                return SolverStatus.EvaluationLimit;
            }

            _trial[column] = right;
            var second = right != x && double.IsFinite(right) && Evaluate(_trial, _values);
            if (!first && !second && opposite != x && double.IsFinite(opposite))
            {
                // Both probes on the roomier side failed. The shorter side can still give a secant.
                if (Evaluations == _options.MaxEvaluations)
                {
                    return SolverStatus.EvaluationLimit;
                }

                left = opposite;
                _trial[column] = left;
                first = Evaluate(_trial, _scratch);
            }

            if (!first && !second)
            {
                // Leave an earlier finite estimate untouched if this was a retry.
                return SolverStatus.NonFiniteValue;
            }

            flat = true;
            var start = first ? left : x;
            var end = second ? right : x;
            for (var i = 0; i < residuals.Length; i++)
            {
                var low = first ? _scratch[i] : residuals[i];
                var high = second ? _values[i] : residuals[i];
                if (oneSided && first && second)
                {
                    // Extrapolate both secants back to x using the actual representable distances.
                    var nearSlope = Slope(x, start, residuals[i], low);
                    var farSlope = Slope(x, end, residuals[i], high);
                    _jacobian[i * _trial.Length + column] =
                        nearSlope + (nearSlope - farSlope) * ((start - x) / (end - start));
                    flat &= low == residuals[i] && high == residuals[i];
                    continue;
                }

                flat &= high == low;
                _jacobian[i * _trial.Length + column] = Slope(start, end, low, high);
            }

            return SolverStatus.Converged;
        }

        private static double Slope(double start, double end, double low, double high)
        {
            var width = end - start;
            var change = high - low;
            return double.IsFinite(change) && double.IsFinite(width)
                ? change / width : ExactProductSum.Slope(start, end, low, high);
        }

        private (double Cosine, bool Blocked, bool Released) ScaleColumns(ReadOnlySpan<double> point,
            ReadOnlySpan<double> rhs)
        {
            var n = _scales.Length;
            double cosine = 0;
            var blocked = false;
            var released = false;
            for (var j = 0; j < n; j++)
            {
                for (var i = 0; i < rhs.Length; i++)
                {
                    _values[i] = _jacobian[i * n + j];
                }

                var atBound = !_lower.IsEmpty && (point[j] == _lower[j] || point[j] == _upper[j]);
                var wasBlocked = atBound && _scales[j] == 0;
                var length = DenseMatrix.Norm(_values);
                if (length == 0)
                {
                    if (atBound)
                    {
                        _scales[j] = 0;
                        blocked |= _lower[j] != _upper[j];
                    }

                    continue;
                }

                // A finite column can have an unrepresentable Euclidean norm.
                // Scaling by its largest magnitude still keeps the QR input bounded.
                var divisor = double.IsFinite(length) ? length : VectorKernels.MaxAbs(_values);
                _scales[j] = Math.Max(_scales[j], divisor);
                double projection = 0;
                for (var i = 0; i < rhs.Length; i++)
                {
                    projection += _values[i] / divisor * rhs[i];
                    _jacobian[i * n + j] = _values[i] / _scales[j];
                }

                if (!double.IsFinite(length))
                {
                    PinnedPrimitives.Divide<double>(_values, divisor, _values);
                    projection /= DenseMatrix.Norm(_values);
                }

                // rhs = -r / ||r||, so the projection has the sign of the descent direction.
                // Reconsider every column at the next linearization, even if it was blocked here.
                if (atBound && ((point[j] == _lower[j] && projection <= 0) ||
                    (point[j] == _upper[j] && projection >= 0)))
                {
                    ClearColumn(j, rhs.Length);
                    _scales[j] = 0;
                    blocked |= _lower[j] != _upper[j];
                    continue;
                }

                released |= wasBlocked && Math.Abs(projection) > _options.GradientTolerance;
                cosine = Math.Max(cosine, Math.Abs(projection));
            }

            return (cosine, blocked, released);
        }
    }

    private static double ProductRatio(double x, double y, double z)
    {
        var product = x * y;
        if (double.IsNormal(product) || x == 0 || y == 0)
        {
            return product / z;
        }

        // Combine exponents separately when the intermediate product is out of range.
        var a = Math.ILogB(x);
        var b = Math.ILogB(y);
        var c = Math.ILogB(z);
        return Math.ScaleB(Math.ScaleB(x, -a) * Math.ScaleB(y, -b) / Math.ScaleB(z, -c), a + b - c);
    }
}
