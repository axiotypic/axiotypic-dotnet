// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;

namespace Axiotypic.Numerics.Optimization;

/// <summary>Limited-memory BFGS with lower and upper bounds on individual parameters.</summary>
public static partial class LbfgsB
{
    /// <summary>Finds a local minimum of a differentiable objective inside a closed box.</summary>
    /// <param name="objective">Return the value and write all partial derivatives, including fixed coordinates.</param>
    /// <param name="initialPoint">A non-empty finite vector, copied and projected before the first call.</param>
    /// <param name="lowerBounds">One lower bound per coordinate. Use negative infinity for no lower bound.</param>
    /// <param name="upperBounds">One upper bound per coordinate. Use positive infinity for no upper bound.</param>
    /// <param name="options">Work limits and tolerance on the infinity norm of x − project(x − gradient).</param>
    /// <returns>The final feasible point, objective and convergence diagnostics.</returns>
    /// <remarks>
    /// Equal finite endpoints fix a coordinate. The solver finds the generalised Cauchy point of
    /// the quadratic model, minimises in its free subspace and searches along a feasible segment.
    /// The strong Wolfe tests use sufficient decrease 1e-4 and curvature 0.9. A step that reaches the
    /// first bound may also be accepted with a negative slope. Within rounding error, halving the
    /// projected gradient norm can satisfy the decrease test. Non-finite trials cause backtracking.
    /// If a search that uses saved correction pairs fails, the solver drops them and tries once more
    /// from the same point. With no finite bounds, the solver uses <see cref="Lbfgs.Minimize"/>
    /// directly. Callback exceptions propagate. Storage is linear in the dimension times the history
    /// size.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The objective is null.</exception>
    /// <exception cref="ArgumentException">Empty vectors, unequal lengths or invalid entries.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid solver settings or excessive workspace.</exception>
    public static LbfgsBResult Minimize(ObjectiveGradient objective, ReadOnlySpan<double> initialPoint,
        ReadOnlySpan<double> lowerBounds, ReadOnlySpan<double> upperBounds, LbfgsOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(objective);
        var n = initialPoint.Length;
        if (n == 0 || !double.IsFinite(Lbfgs.Norm(initialPoint)))
        {
            throw new ArgumentException("Supply at least one parameter and only finite values.", nameof(initialPoint));
        }

        if (lowerBounds.Length != n || upperBounds.Length != n)
        {
            throw new ArgumentException("Supply one lower and one upper bound for each parameter.");
        }

        var bounded = false;
        for (var i = 0; i < n; i++)
        {
            var lower = lowerBounds[i];
            var upper = upperBounds[i];
            if (!(lower <= upper) || double.IsPositiveInfinity(lower) || double.IsNegativeInfinity(upper))
            {
                throw new ArgumentException("Bounds must be ordered and admit a finite value for each parameter.");
            }

            bounded |= double.IsFinite(lower) || double.IsFinite(upper);
        }

        if (!bounded)
        {
            var result = Lbfgs.Minimize(objective, initialPoint, options);
            return new(result.Point, result.Value, result.GradientNorm,
                result.Iterations, result.Evaluations, result.Status);
        }

        options = Lbfgs.Check(options);
        var capacity = Math.Min(options.HistorySize, Math.Min(options.MaxIterations, options.MaxEvaluations));
        if (capacity > (Array.MaxLength - 12L * n) / (4L * n + 5))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The L-BFGS-B workspace is too large.");
        }

        var storage = ArrayPool<double>.Shared.Rent(12 * n + capacity * (4 * n + 5));
        var order = ArrayPool<int>.Shared.Rent(n);
        try
        {
            var search = new Search(lowerBounds, upperBounds, storage, order.AsSpan(0, n), capacity);
            return search.Run(objective, initialPoint.ToArray(), options);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(order);
            ArrayPool<double>.Shared.Return(storage);
        }
    }

    private ref partial struct Search
    {
        private readonly ReadOnlySpan<double> _lower;
        private readonly ReadOnlySpan<double> _upper;
        private readonly Span<double> _gradient;
        private readonly Span<double> _trial;
        private readonly Span<double> _trialGradient;
        private readonly Span<double> _target;
        private readonly Span<double> _direction;
        private readonly Span<double> _negativeGradient;
        private readonly Span<double> _offset;
        private readonly Span<double> _residual;
        private readonly Span<double> _product;
        private readonly Span<double> _solution;
        private readonly Span<double> _times;
        private readonly Span<double> _tail;
        private readonly Span<int> _order;
        private readonly Span<double> _steps;
        private readonly Span<double> _changes;
        private readonly Span<double> _basis;
        private readonly Span<double> _gamma;
        private readonly Span<double> _moving;
        private readonly Span<double> _stopped;
        private int _count;
        private int _next;

        public Search(ReadOnlySpan<double> lower, ReadOnlySpan<double> upper, Span<double> storage,
            Span<int> order, int capacity)
        {
            _lower = lower;
            _upper = upper;
            _order = order;
            var n = lower.Length;
            _gradient = storage[..n];
            _trial = storage.Slice(n, n);
            _trialGradient = storage.Slice(2 * n, n);
            _target = storage.Slice(3 * n, n);
            _direction = storage.Slice(4 * n, n);
            _negativeGradient = storage.Slice(5 * n, n);
            _offset = storage.Slice(6 * n, n);
            _residual = storage.Slice(7 * n, n);
            _product = storage.Slice(8 * n, n);
            _solution = storage.Slice(9 * n, n);
            _times = storage.Slice(10 * n, n);
            _tail = storage.Slice(11 * n, n);
            var size = n * capacity;
            storage = storage[(12 * n)..];
            _steps = storage[..size];
            _changes = storage.Slice(size, size);
            _basis = storage.Slice(2 * size, 2 * size);
            _gamma = storage.Slice(4 * size, capacity);
            _moving = storage.Slice(4 * size + capacity, 2 * capacity);
            _stopped = storage.Slice(4 * size + 3 * capacity, 2 * capacity);
        }

        public LbfgsBResult Run(ObjectiveGradient objective, double[] point, LbfgsOptions options)
        {
            for (var i = 0; i < point.Length; i++)
            {
                point[i] = Math.Clamp(point[i], _lower[i], _upper[i]);
            }

            _gradient.Fill(double.NaN);
            var value = objective(point, _gradient);
            var norm = ProjectedNorm(point, _gradient);
            var iterations = 0;
            var evaluations = 1;
            var status = SolverStatus.NonFiniteValue;
            while (double.IsFinite(value) && double.IsFinite(norm))
            {
                if (norm <= options.GradientTolerance)
                {
                    status = SolverStatus.Converged;
                    break;
                }

                if (iterations == options.MaxIterations || evaluations == options.MaxEvaluations)
                {
                    status = iterations == options.MaxIterations
                        ? SolverStatus.IterationLimit
                        : SolverStatus.EvaluationLimit;
                    break;
                }

                if (!BuildTarget(point))
                {
                    if (_count == 0)
                    {
                        status = SolverStatus.Stagnation;
                        break;
                    }

                    _count = _next = 0;
                    continue;
                }

                status = LineSearch(objective, options, point, value, norm, ref evaluations,
                    out var nextValue, out var nextNorm);
                if (status != SolverStatus.Converged)
                {
                    if (_count > 0 && status != SolverStatus.EvaluationLimit)
                    {
                        // Retry an unsuccessful quasi-Newton direction once with a diagonal model.
                        _count = _next = 0;
                        continue;
                    }

                    break;
                }

                AddCorrection(point);
                _trial.CopyTo(point);
                _trialGradient.CopyTo(_gradient);
                value = nextValue;
                norm = nextNorm;
                iterations++;
            }

            return new(point, value, norm, iterations, evaluations, status);
        }

        private readonly double ProjectedNorm(ReadOnlySpan<double> point, ReadOnlySpan<double> gradient)
        {
            var norm = 0.0;
            for (var i = 0; i < point.Length; i++)
            {
                var g = gradient[i];
                if (!double.IsFinite(g))
                {
                    return Math.Abs(g);
                }

                // Avoid losing a small gradient when its subtraction rounds back to x.
                var distance = g < 0 ? _upper[i] - point[i] : point[i] - _lower[i];
                norm = Math.Max(norm, Math.Min(Math.Abs(g), distance));
            }

            return norm;
        }
    }
}
