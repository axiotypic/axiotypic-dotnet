// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Optimization;

/// <summary>Unconstrained local minimization by limited-memory BFGS.</summary>
/// <remarks>Based on <see href="https://doi.org/10.1007/bf01589116">Liu and Nocedal (1989)</see>.</remarks>
public static partial class Lbfgs
{
    private static readonly LbfgsOptions s_default = new();

    /// <summary>Seeks a local minimum using first derivatives and a strong Wolfe line search.</summary>
    /// <param name="objective">A deterministic function supplying the value and gradient together.</param>
    /// <param name="initialPoint">Non-empty finite parameter vector. The search takes its own copy.</param>
    /// <param name="options">Optional work limits and absolute gradient tolerance.</param>
    /// <returns>The last accepted iterate and a termination status. Inspect <see cref="LbfgsResult.Converged"/>.</returns>
    /// <remarks>
    /// The strong Wolfe tests use sufficient decrease 1e-4 and curvature 0.9. When the predicted
    /// decrease is within 2⁻⁴⁶ of the loss and the observed change within 2⁻⁴⁰, rounding can hide the
    /// decrease. Both limits are 2⁻³⁰ once the predicted decrease is at most 2⁻¹⁰ of the decrease since
    /// the initial point. The search then judges the step by its slopes instead. If the computed loss
    /// rises, it also evaluates the midpoint of the step. After 100 such steps without progress, it
    /// stops with <see cref="SolverStatus.Stagnation"/>. Progress is a smaller gradient norm, or a fall
    /// in the computed loss if it has not risen since that norm was last reached.
    /// Non-finite trial values or derivatives cause backtracking. If a search along a quasi-Newton
    /// direction fails, the solver drops the saved pairs and tries steepest descent once from the same
    /// point. An invalid initial evaluation stops the search immediately. Exceptions from the objective
    /// propagate to the caller.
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
        var capacity = options.Capacity;
        if (capacity > (Array.MaxLength - 6L * n) / (2L * n + 2))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The requested L-BFGS workspace is too large.");
        }

        using var storage = new PooledBuffer<double>(6 * n + 2 * capacity * (n + 1));
        return Solve(objective, initialPoint.ToArray(), options, capacity, storage.Values);
    }

    private static LbfgsResult Solve(ObjectiveGradient objective, double[] point, LbfgsOptions options,
        int capacity, Span<double> storage)
    {
        var n = point.Length;
        var gradient = storage[..n];
        var direction = storage.Slice(n, n);
        var trial = storage.Slice(2 * n, n);
        var trialGradient = storage.Slice(3 * n, n);
        var midpoint = storage.Slice(4 * n, n);
        var midpointGradient = storage.Slice(5 * n, n);
        var history = new History(n, capacity, storage[(6 * n)..]);

        var initialValue = Evaluate(objective, point, gradient);
        var value = initialValue;
        var norm = Norm(gradient);
        var evaluations = 1;
        var iterations = 0;
        var status = double.IsFinite(value) && double.IsFinite(norm)
            ? options.Stop(norm, iterations, evaluations)
            : SolverStatus.NonFiniteValue;
        var stall = new StallCounter(norm);
        while (status is null)
        {
            var slope = history.Direction(point, gradient, norm, options, direction, out var step);
            if (!double.IsFinite(slope))
            {
                status = SolverStatus.NonFiniteValue;
                break;
            }

            var search = Search(objective, options, point, value, initialValue - value, direction, slope, step,
                trial, trialGradient, midpoint, midpointGradient, ref evaluations,
                out var trialValue, out var trialNorm, out var hidden);
            if (search != SolverStatus.Converged)
            {
                if (search != SolverStatus.EvaluationLimit && history.Clear())
                {
                    // Retry once by steepest descent from the same point.
                    continue;
                }

                status = search;
                break;
            }

            iterations++;
            status = options.Stop(trialNorm, iterations, evaluations) ??
                (stall.Add(trialNorm, hidden, trialValue - value) ? SolverStatus.Stagnation : null);
            if (status is null)
            {
                history.Add(point, gradient, trial, trialGradient);
                trialGradient.CopyTo(gradient);
            }

            trial.CopyTo(point);
            value = trialValue;
            norm = trialNorm;
        }

        return new(point, value, norm, iterations, evaluations, status.Value);
    }

    internal static double Evaluate(ObjectiveGradient objective, ReadOnlySpan<double> point, Span<double> gradient)
    {
        // A partially written gradient must never reuse a derivative from the pool or a previous trial.
        gradient.Fill(double.NaN);
        return objective(point, gradient);
    }

    internal static LbfgsOptions Check(LbfgsOptions? options)
    {
        options ??= s_default;
        if (!double.IsFinite(options.GradientTolerance) || options.GradientTolerance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The gradient tolerance must be finite and non-negative.");
        }

        if (options.InitialStep is { } step && !(step > 0 && double.IsFinite(step)))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The initial step must be positive and finite.");
        }

        if (options.MaxIterations <= 0 || options.MaxEvaluations <= 0 ||
            options.MaxLineSearchEvaluations <= 0 || options.HistorySize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "History size and work limits must be positive.");
        }

        return options;
    }

    internal static double Norm(ReadOnlySpan<double> vector) => VectorKernels.MaxAbs(vector);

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
            PinnedPrimitives.Subtract(trial, point, step);
            PinnedPrimitives.Subtract(trialGradient, gradient, difference);
            var squaredNorm = PinnedPrimitives.Dot<double>(difference, difference);
            if (!double.IsNormal(squaredNorm))
            {
                // A common scaling of s and y leaves both the BFGS update and
                // (s·y)/(y·y) unchanged. Keep the stored pair on the same scale
                // so that the two-loop recursion uses the corresponding curvature.
                var magnitude = Norm(difference);
                if (magnitude > 0 && double.IsFinite(magnitude))
                {
                    var factor = Math.ScaleB(1, Math.Min(1023, -Math.ILogB(magnitude)));
                    PinnedPrimitives.Multiply<double>(step, factor, step);
                    PinnedPrimitives.Multiply<double>(difference, factor, difference);
                    squaredNorm = PinnedPrimitives.Dot<double>(difference, difference);
                }
            }

            var curvature = PinnedPrimitives.Dot<double>(step, difference);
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
            LbfgsOptions options, Span<double> direction, out double step)
        {
            step = 1;
            if (_count > 0)
            {
                PinnedPrimitives.Negate(gradient, direction);
                var index = _next;
                for (var i = 0; i < _count; i++)
                {
                    index = index == 0 ? _curvature.Length - 1 : index - 1;
                    _alpha[index] = PinnedPrimitives.Dot<double>(Step(index), direction) / _curvature[index];
                    PinnedPrimitives.MultiplyAdd<double>(Difference(index), -_alpha[index], direction, direction);
                }

                PinnedPrimitives.Multiply<double>(direction, _scale, direction);
                for (var i = 0; i < _count; i++)
                {
                    var beta = PinnedPrimitives.Dot<double>(Difference(index), direction) / _curvature[index];
                    PinnedPrimitives.MultiplyAdd<double>(Step(index), _alpha[index] - beta, direction, direction);
                    index = (index + 1) % _curvature.Length;
                }

                var slope = PinnedPrimitives.Dot<double>(gradient, direction);
                if (slope < 0 && double.IsFinite(slope))
                {
                    return slope;
                }

                Clear();
            }

            // Scale every steepest descent step to its dominant coordinate. After
            // a restart, a unit step can still round back to the current point.
            PinnedPrimitives.Divide(gradient, -norm, direction);
            step = options.SteepestStep(point[TensorPrimitives.IndexOfMaxMagnitude(direction)]);
            var derivative = PinnedPrimitives.Dot<double>(gradient, direction);
            if (double.IsFinite(derivative))
            {
                return derivative;
            }

            // The sum can overflow even with finite gradients and a unit direction.
            // Divide by a power of two larger than the dimension and compensate in
            // the step length to preserve the initial trial displacement.
            var divisor = Math.ScaleB(1, Math.ILogB(_dimension) + 1);
            PinnedPrimitives.Divide(direction, divisor, direction);
            step = Math.Min(double.MaxValue, step * divisor);
            return PinnedPrimitives.Dot<double>(gradient, direction);
        }

        private readonly Span<double> Step(int index) => _steps.Slice(index * _dimension, _dimension);

        private readonly Span<double> Difference(int index) => _differences.Slice(index * _dimension, _dimension);
    }
}
