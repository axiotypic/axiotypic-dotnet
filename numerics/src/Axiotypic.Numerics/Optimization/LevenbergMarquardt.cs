// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Optimization;

/// <summary>Writes all residuals and their first derivatives at the supplied point.</summary>
/// <param name="point">Current parameter vector.</param>
/// <param name="residuals">Destination for one residual per observation.</param>
/// <param name="jacobian">
/// Row-major derivatives. Write the derivative of residual i with respect to parameter j
/// at <c>i * point.Length + j</c>.
/// </param>
public delegate void ResidualJacobian(ReadOnlySpan<double> point, Span<double> residuals, Span<double> jacobian);

/// <summary>Writes all residuals at the supplied point for a fit with numerical derivatives.</summary>
/// <param name="point">Current parameter vector.</param>
/// <param name="residuals">Destination for one residual per observation.</param>
public delegate void ResidualFunction(ReadOnlySpan<double> point, Span<double> residuals);

/// <summary>Unconstrained nonlinear least squares with adaptive Levenberg–Marquardt damping.</summary>
public static partial class LevenbergMarquardt
{
    private static readonly LevenbergMarquardtOptions s_default = new();

    /// <summary>Locally minimizes half the sum of squared residuals using an analytic Jacobian.</summary>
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
    public static LevenbergMarquardtResult Minimize(ResidualJacobian function, ReadOnlySpan<double> initialPoint,
        int residualCount, LevenbergMarquardtOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(function);
        return Fit(function, null, initialPoint, residualCount, options ?? s_default);
    }

    /// <summary>Locally minimizes half the sum of squared residuals using numerical derivatives.</summary>
    /// <param name="function">Deterministic callback that fills the residual span on every call.</param>
    /// <param name="initialPoint">Nonempty, finite starting vector. The fit takes its own copy.</param>
    /// <param name="residualCount">Number of residuals returned by the callback.</param>
    /// <param name="options">Optional stopping tolerances, difference step and work limits.</param>
    /// <remarks>
    /// Central differences normally use two extra evaluations per parameter at each linearization.
    /// A small nonzero parameter with zero estimated sensitivity gets a second pair of probes
    /// at the absolute difference step. If one side leaves the finite domain, the derivative
    /// uses the other side.
    /// </remarks>
    /// <inheritdoc cref="Minimize(ResidualJacobian, ReadOnlySpan{double}, int, LevenbergMarquardtOptions)"/>
    public static LevenbergMarquardtResult Minimize(ResidualFunction function, ReadOnlySpan<double> initialPoint,
        int residualCount, LevenbergMarquardtOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(function);
        return Fit(null, function, initialPoint, residualCount, options ?? s_default);
    }

    private static LevenbergMarquardtResult Fit(ResidualJacobian? analytic, ResidualFunction? numerical,
        ReadOnlySpan<double> initialPoint, int residualCount, LevenbergMarquardtOptions options)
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
        var size = (long)m * n + (long)n * n + 6L * n + 2L * m;
        if (size > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(residualCount), "The requested workspace is too large.");
        }

        var point = initialPoint.ToArray();
        var residuals = new double[m];
        var buffer = ArrayPool<double>.Shared.Rent((int)size);
        try
        {
            var solver = new Solver(analytic, numerical, options, m, n, buffer);
            var status = solver.Run(point, residuals);
            return new(point, residuals, DenseMatrix.Norm(residuals), solver.Iterations, solver.Evaluations, status);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }

        static bool Valid(double tolerance) => double.IsFinite(tolerance) && tolerance >= 0;
    }

    private ref struct Solver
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

        public Solver(ResidualJacobian? analytic, ResidualFunction? numerical, LevenbergMarquardtOptions options,
            int m, int n, Span<double> storage)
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
        }

        public int Iterations { get; private set; }
        public int Evaluations { get; private set; }

        public SolverStatus Run(Span<double> point, Span<double> residuals)
        {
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
                // A scale of zero marks a parameter whose column has always been zero. Any
                // other value would compare the parameter with the units of the residuals.
                TensorPrimitives.Divide(residuals, -norm, _scratch);
                var cosine = ScaleColumns(_scratch);
                if (cosine <= _options.GradientTolerance)
                {
                    return SolverStatus.Converged;
                }

                if (Iterations == _options.MaxIterations)
                {
                    return SolverStatus.IterationLimit;
                }

                if (Evaluations == _options.MaxEvaluations)
                {
                    return SolverStatus.EvaluationLimit;
                }

                // A parameter that no residual has depended on yet has no scale. With any other, its value could
                // exceed the size of the rest by so much that every step would look negligible.
                for (var i = 0; i < point.Length; i++)
                {
                    _work[i] = _scales[i] == 0 ? 0 : ProductRatio(point[i], _scales[i], norm);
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
                var r = qr.GetR();
                var rejection = SolverStatus.Stagnation;
                while (true)
                {
                    if (Evaluations == _options.MaxEvaluations)
                    {
                        return SolverStatus.EvaluationLimit;
                    }

                    var length = ComputeStep(r, _right, radius, _triangle, _step, _work, out var predicted);
                    if (!double.IsFinite(length) || !double.IsFinite(predicted))
                    {
                        return rejection;
                    }

                    var tiny = _options.StepTolerance > 0 && length <= _options.StepTolerance * size;
                    for (var k = 0; k < point.Length; k++)
                    {
                        var j = qr.ColumnPermutation[k];
                        _trial[j] = _scales[j] == 0 ? point[j] : point[j] + ProductRatio(_step[k], norm, _scales[j]);
                    }

                    if (_trial.SequenceEqual(point) || length == 0)
                    {
                        return tiny && rejection != SolverStatus.NonFiniteValue ? SolverStatus.Converged : rejection;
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
                    if (gain >= 1e-4)
                    {
                        _trial.CopyTo(point);
                        _values.CopyTo(residuals);
                        Iterations++;
                    }

                    if (tiny || (_options.FunctionTolerance > 0 && predicted <= _options.FunctionTolerance &&
                        Math.Abs(actual) <= _options.FunctionTolerance && gain <= 2))
                    {
                        return SolverStatus.Converged;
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

                    if (gain >= 1e-4)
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
            residuals.Fill(double.NaN);
            Evaluations++;
            if (_analytic is not null)
            {
                _jacobian.Fill(double.NaN);
                _analytic(point, residuals, _jacobian);
                return VectorKernels.AllFinite(residuals) && VectorKernels.AllFinite(_jacobian);
            }

            _numerical!(point, residuals);
            return VectorKernels.AllFinite(residuals);
        }

        private SolverStatus Differentiate(ReadOnlySpan<double> point, ReadOnlySpan<double> residuals)
        {
            point.CopyTo(_trial);
            for (var j = 0; j < point.Length; j++)
            {
                var x = point[j];
                var size = Math.Abs(x);
                var step = _options.DifferenceStep;
                if (size < 1e-8 * _sizes[j])
                {
                    // The last step cancelled nearly all of the parameter, and what is left may be rounding error.
                    // A change relative to that would measure rounding in the residuals, so keep the size from before.
                    // The default is about the best relative step, and a coarser one could pass over a small solution.
                    size = _sizes[j];
                    step = Math.Min(step, LevenbergMarquardtOptions.DefaultDifferenceStep);
                }
                else
                {
                    _sizes[j] = size;
                }

                var h = (size == 0 ? 1 : size) * step;
                var status = DifferenceColumn(j, x, h, residuals, out var flat);
                if (status != SolverStatus.Converged)
                {
                    return status;
                }

                // At very small parameter values, relative perturbations may be
                // invisible in the residuals. Retry once at the step used at zero.
                if (flat && Math.Abs(x) < _options.DifferenceStep && h < _options.DifferenceStep)
                {
                    status = DifferenceColumn(j, x, _options.DifferenceStep, residuals, out _);
                    if (status == SolverStatus.EvaluationLimit)
                    {
                        return status;
                    }
                }

                _trial[j] = x;
            }

            return VectorKernels.AllFinite(_jacobian) ? SolverStatus.Converged : SolverStatus.NonFiniteValue;
        }

        private SolverStatus DifferenceColumn(int column, double x, double h, ReadOnlySpan<double> residuals, out bool flat)
        {
            flat = false;
            var left = x - h < x ? x - h : Math.BitDecrement(x);
            var right = x + h > x ? x + h : Math.BitIncrement(x);
            if (Evaluations == _options.MaxEvaluations)
            {
                return SolverStatus.EvaluationLimit;
            }

            _trial[column] = left;
            var below = double.IsFinite(left) && Evaluate(_trial, _scratch);
            if (Evaluations == _options.MaxEvaluations)
            {
                return SolverStatus.EvaluationLimit;
            }

            _trial[column] = right;
            var above = double.IsFinite(right) && Evaluate(_trial, _values);
            if (!below && !above)
            {
                // Leave an earlier finite estimate untouched if this was a retry.
                return SolverStatus.NonFiniteValue;
            }

            flat = true;
            var width = (above ? right : x) - (below ? left : x);
            for (var i = 0; i < residuals.Length; i++)
            {
                var low = below ? _scratch[i] : residuals[i];
                var high = above ? _values[i] : residuals[i];
                flat &= high == low;
                _jacobian[i * _trial.Length + column] = (high - low) / width;
            }

            return SolverStatus.Converged;
        }

        private double ScaleColumns(ReadOnlySpan<double> rhs)
        {
            var n = _scales.Length;
            double cosine = 0;
            for (var j = 0; j < n; j++)
            {
                for (var i = 0; i < rhs.Length; i++)
                {
                    _values[i] = _jacobian[i * n + j];
                }

                var length = DenseMatrix.Norm(_values);
                if (length == 0)
                {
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
                    TensorPrimitives.Divide<double>(_values, divisor, _values);
                    projection /= DenseMatrix.Norm(_values);
                }

                cosine = Math.Max(cosine, Math.Abs(projection));
            }

            return cosine;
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
