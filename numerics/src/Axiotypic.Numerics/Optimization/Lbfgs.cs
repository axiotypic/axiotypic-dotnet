// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Optimization;

/// <summary>Returns a scalar objective at <paramref name="point"/> and writes its gradient.</summary>
/// <param name="point">The current parameter values.</param>
/// <param name="gradient">Write each partial derivative in parameter order, replacing every entry.</param>
public delegate double ObjectiveGradient(ReadOnlySpan<double> point, Span<double> gradient);

/// <summary>Unconstrained local minimization by limited-memory BFGS.</summary>
public static partial class Lbfgs
{
    private static readonly LbfgsOptions s_default = new();

    /// <summary>Minimizes a smooth objective using its first derivatives and a strong Wolfe line search.</summary>
    /// <param name="objective">A deterministic function supplying the value and gradient together.</param>
    /// <param name="initialPoint">Non-empty finite parameter vector. The search takes its own copy.</param>
    /// <param name="options">Optional work limits and absolute gradient tolerance.</param>
    /// <returns>The last accepted iterate and a termination status. Inspect <see cref="LbfgsResult.Converged"/>.</returns>
    /// <remarks>
    /// The strong Wolfe tests use sufficient decrease 1e-4 and curvature 0.9. When both the predicted
    /// and observed changes are within rounding error, the decrease test also accepts a step that
    /// at least halves the gradient norm and satisfies the curvature test. Non-finite trial values or
    /// derivatives cause backtracking. If a search along a quasi-Newton direction fails, the solver
    /// drops the saved pairs and tries steepest descent once from the same point. An invalid initial
    /// evaluation stops the search immediately. Exceptions from the objective propagate to the caller.
    /// Storage is linear in the number of parameters times the history size.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The objective is null.</exception>
    /// <exception cref="ArgumentException">The initial point is empty or contains a non-finite value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The tolerance is negative or non-finite, a count is non-positive or the workspace is too large.
    /// </exception>
    public static LbfgsResult Minimize(ObjectiveGradient objective, ReadOnlySpan<double> initialPoint,
        LbfgsOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(objective);
        if (initialPoint.IsEmpty || !VectorKernels.AllFinite(initialPoint))
        {
            throw new ArgumentException("Supply at least one parameter and only finite values.", nameof(initialPoint));
        }

        options = Check(options);
        var n = initialPoint.Length;
        var capacity = Math.Min(options.HistorySize, Math.Min(options.MaxIterations, options.MaxEvaluations));
        if (capacity > (Array.MaxLength - 4L * n) / (2L * n + 2))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The requested L-BFGS workspace is too large.");
        }

        var storage = ArrayPool<double>.Shared.Rent(4 * n + 2 * capacity * (n + 1));
        try
        {
            return Solve(objective, initialPoint.ToArray(), options, capacity, storage);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(storage);
        }
    }

    private static LbfgsResult Solve(ObjectiveGradient objective, double[] point, LbfgsOptions options,
        int capacity, Span<double> storage)
    {
        var n = point.Length;
        var gradient = storage[..n];
        var direction = storage.Slice(n, n);
        var trial = storage.Slice(2 * n, n);
        var trialGradient = storage.Slice(3 * n, n);
        var history = new History(n, capacity, storage[(4 * n)..]);

        gradient.Fill(double.NaN);
        var value = objective(point, gradient);
        var norm = Norm(gradient);
        var evaluations = 1;
        var iterations = 0;
        var status = SolverStatus.NonFiniteValue;
        if (double.IsFinite(value) && double.IsFinite(norm))
        {
            while (true)
            {
                if (norm <= options.GradientTolerance)
                {
                    status = SolverStatus.Converged;
                    break;
                }

                if (iterations == options.MaxIterations)
                {
                    status = SolverStatus.IterationLimit;
                    break;
                }

                if (evaluations == options.MaxEvaluations)
                {
                    status = SolverStatus.EvaluationLimit;
                    break;
                }

                var slope = history.Direction(point, gradient, norm, direction, out var step);
                if (!double.IsFinite(slope))
                {
                    status = SolverStatus.NonFiniteValue;
                    break;
                }

                status = Search(objective, options, point, value, norm, direction, slope, step, trial, trialGradient,
                    ref evaluations, out var trialValue, out var trialNorm);
                if (status != SolverStatus.Converged)
                {
                    if (status != SolverStatus.EvaluationLimit && history.Clear())
                    {
                        // Retry an unsuccessful quasi-Newton direction once by steepest descent.
                        continue;
                    }

                    break;
                }

                history.Add(point, gradient, trial, trialGradient);
                trial.CopyTo(point);
                trialGradient.CopyTo(gradient);
                value = trialValue;
                norm = trialNorm;
                iterations++;
            }
        }

        return new(point, value, norm, iterations, evaluations, status);
    }

    internal static LbfgsOptions Check(LbfgsOptions? options)
    {
        options ??= s_default;
        if (!double.IsFinite(options.GradientTolerance) || options.GradientTolerance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The gradient tolerance must be finite and non-negative.");
        }

        if (options.MaxIterations <= 0 || options.MaxEvaluations <= 0 ||
            options.MaxLineSearchEvaluations <= 0 || options.HistorySize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "History size and work limits must be positive.");
        }

        return options;
    }

    internal static double Norm(ReadOnlySpan<double> vector) => Math.Abs(TensorPrimitives.MaxMagnitude(vector));

    // The two-loop recursion applies the inverse-Hessian approximation to -g. Keep correction
    // pairs in a ring so that adding an iterate costs O(n), even when the history is full.
    private ref struct History
    {
        private readonly int _dimension;
        private readonly Span<double> _steps;
        private readonly Span<double> _differences;
        private readonly Span<double> _curvature;
        private readonly Span<double> _alpha;
        private int _count;
        private int _next;
        private double _scale;

        public History(int n, int capacity, Span<double> storage)
        {
            _dimension = n;
            var size = n * capacity;
            _steps = storage[..size];
            _differences = storage.Slice(size, size);
            _curvature = storage.Slice(2 * size, capacity);
            _alpha = storage.Slice(2 * size + capacity, capacity);
        }

        // Returns whether there were any pairs to drop.
        public bool Clear()
        {
            var any = _count > 0;
            _count = _next = 0;
            return any;
        }

        public void Add(ReadOnlySpan<double> point, ReadOnlySpan<double> gradient,
            ReadOnlySpan<double> trial, ReadOnlySpan<double> trialGradient)
        {
            var step = Step(_next);
            var difference = Difference(_next);
            TensorPrimitives.Subtract(trial, point, step);
            TensorPrimitives.Subtract(trialGradient, gradient, difference);
            var squaredNorm = TensorPrimitives.Dot<double>(difference, difference);
            if (!double.IsNormal(squaredNorm))
            {
                // A common scaling of s and y leaves both the BFGS update and
                // (s·y)/(y·y) unchanged. Keep the stored pair on the same scale
                // so that the two-loop recursion uses the corresponding curvature.
                var magnitude = Norm(difference);
                if (magnitude > 0 && double.IsFinite(magnitude))
                {
                    var factor = Math.ScaleB(1, Math.Min(1023, -Math.ILogB(magnitude)));
                    TensorPrimitives.Multiply<double>(step, factor, step);
                    TensorPrimitives.Multiply<double>(difference, factor, difference);
                    squaredNorm = TensorPrimitives.Dot<double>(difference, difference);
                }
            }

            var curvature = TensorPrimitives.Dot<double>(step, difference);
            _scale = curvature / squaredNorm;
            if (_scale <= 0 || !double.IsFinite(_scale))
            {
                // The curvature must be positive. Restart if rounding or scaling has destroyed it.
                Clear();
                return;
            }

            _curvature[_next] = curvature;
            _next = (_next + 1) % _curvature.Length;
            _count = Math.Min(_count + 1, _curvature.Length);
        }

        public double Direction(ReadOnlySpan<double> point, ReadOnlySpan<double> gradient, double norm,
            Span<double> direction, out double step)
        {
            step = 1;
            if (_count > 0)
            {
                TensorPrimitives.Negate(gradient, direction);
                var index = _next;
                for (var i = 0; i < _count; i++)
                {
                    index = index == 0 ? _curvature.Length - 1 : index - 1;
                    _alpha[index] = TensorPrimitives.Dot<double>(Step(index), direction) / _curvature[index];
                    TensorPrimitives.MultiplyAdd<double>(Difference(index), -_alpha[index], direction, direction);
                }

                TensorPrimitives.Multiply<double>(direction, _scale, direction);
                for (var i = 0; i < _count; i++)
                {
                    var beta = TensorPrimitives.Dot<double>(Difference(index), direction) / _curvature[index];
                    TensorPrimitives.MultiplyAdd<double>(Step(index), _alpha[index] - beta, direction, direction);
                    index = (index + 1) % _curvature.Length;
                }

                var slope = TensorPrimitives.Dot<double>(gradient, direction);
                if (slope < 0 && double.IsFinite(slope))
                {
                    return slope;
                }

                Clear();
            }

            // Scale every steepest descent step to its dominant coordinate. After
            // a restart, a unit step can still round back to the current point.
            TensorPrimitives.Divide(gradient, -norm, direction);
            step = Math.Max(1, Math.Abs(point[TensorPrimitives.IndexOfMaxMagnitude(direction)]));
            var derivative = TensorPrimitives.Dot<double>(gradient, direction);
            if (double.IsFinite(derivative))
            {
                return derivative;
            }

            // The sum can overflow even with finite gradients and a unit direction.
            // Divide by a power of two larger than the dimension and compensate in
            // the step length to preserve the initial trial displacement.
            var divisor = Math.ScaleB(1, Math.ILogB(_dimension) + 1);
            TensorPrimitives.Divide(direction, divisor, direction);
            step = Math.Min(double.MaxValue, step * divisor);
            return TensorPrimitives.Dot<double>(gradient, direction);
        }

        private readonly Span<double> Step(int index) => _steps.Slice(index * _dimension, _dimension);

        private readonly Span<double> Difference(int index) => _differences.Slice(index * _dimension, _dimension);
    }
}
