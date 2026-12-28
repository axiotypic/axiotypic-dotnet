// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Solves non-stiff ordinary differential equations from an initial condition.</summary>
public static partial class Ode
{
    private static readonly OdeOptions s_default = new();
    private static readonly double s_tinySlope = Math.ScaleB(1, -900);
    private static readonly double s_slopeBoost = Math.ScaleB(1, 128);

    // The number of failed trials after which an adaptive method checks its progress, and the least progress
    // that lets it go on, as a share of the time still to cover.
    private const int FailureRun = 20;
    private const double LeastProgress = 1e-6;

    /// <summary>Integrate a scalar equation dy/dt = function(t, y) forward or backward in time.</summary>
    /// <remarks>The arguments and options follow the rules of the overload for systems.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> or the event list is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A time or the initial value is not finite, the length of the interval
    /// overflows, or an option is out of range.</exception>
    /// <exception cref="ArgumentException">The options hold an invalid event or more than one absolute tolerance.</exception>
#pragma warning disable RS0027 // The token overload requires all six arguments, so existing calls keep their binding.
    public static OdeSolution Solve(Func<double, double, double> function, double initialTime, double initialValue,
        double finalTime, OdeOptions? options = null) =>
        Solve(function, initialTime, initialValue, finalTime, options, CancellationToken.None);
#pragma warning restore RS0027

    /// <summary>Integrate a scalar equation dy/dt = function(t, y) forward or backward in time.</summary>
    /// <remarks>
    /// Supply null for the default options. The solver checks the token before each derivative or event call,
    /// including retries and event searches. A costly callback can check the same token while it runs.
    /// Callback exceptions propagate. Inspect the solution status for numerical failures and limits.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> or the event list is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A time or the initial value is not finite, the length of the interval
    /// overflows, or an option is out of range.</exception>
    /// <exception cref="ArgumentException">The options hold an invalid event or more than one absolute tolerance.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation. No solution is returned.</exception>
    public static OdeSolution Solve(Func<double, double, double> function, double initialTime, double initialValue,
        double finalTime, OdeOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(function);
        if (!double.IsFinite(initialValue))
        {
            throw new ArgumentOutOfRangeException(nameof(initialValue));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Solve((t, y, dy) => dy[0] = function(t, y[0]), initialTime, [initialValue], finalTime, options,
            cancellationToken);
    }

    /// <summary>Integrate a system from a nonempty initial state. The callback must write all derivatives.</summary>
    /// <remarks>
    /// The solver copies the initial state, tolerances and event list and validates them before calling any derivative
    /// or event function. Callback exceptions propagate to the caller. Inspect the solution status for early termination.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> or the event list is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A time is not finite, the length of the interval overflows, or an
    /// option is out of range.</exception>
    /// <exception cref="ArgumentException">The initial state is empty, too large for the workspace or contains a
    /// non-finite value, the number of absolute tolerances does not match it, or an event is invalid.</exception>
#pragma warning disable RS0027 // The token overload requires all six arguments, so existing calls keep their binding.
    public static OdeSolution Solve(OdeFunction function, double initialTime, ReadOnlySpan<double> initialState,
        double finalTime, OdeOptions? options = null) =>
        Solve(function, initialTime, initialState, finalTime, options, CancellationToken.None);
#pragma warning restore RS0027

    /// <summary>Integrate a system from a nonempty initial state. The callback must write all derivatives.</summary>
    /// <remarks>
    /// Supply null for the default options. The solver checks the token before each derivative or event call,
    /// including retries and event searches. A costly callback can check the same token while it runs.
    /// Callback exceptions propagate. Inspect the solution status for numerical failures and limits.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> or the event list is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A time is not finite, the length of the interval overflows, or an
    /// option is out of range.</exception>
    /// <exception cref="ArgumentException">The initial state is empty, too large for the workspace or contains a
    /// non-finite value, the number of absolute tolerances does not match it, or an event is invalid.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation. No solution is returned.</exception>
    public static OdeSolution Solve(OdeFunction function, double initialTime, ReadOnlySpan<double> initialState,
        double finalTime, OdeOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(function);
        if (!double.IsFinite(initialTime))
        {
            throw new ArgumentOutOfRangeException(nameof(initialTime));
        }

        if (!double.IsFinite(finalTime) || !double.IsFinite(finalTime - initialTime))
        {
            throw new ArgumentOutOfRangeException(nameof(finalTime), "The time and interval length must be finite.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        options = Validate(options ?? s_default, initialState.Length, out var events);
        var stageCount = StageCount(options.Method);
        // Two states, scratch, the method's stages and, only if needed, the dense polynomial.
        var width = 3 + stageCount + (options.DenseOutput || events.Length != 0 ? OdeInterpolation.Width : 0);
        if (initialState.Length > Array.MaxLength / width)
        {
            throw new ArgumentException("The system is too large for the solver workspace.", nameof(initialState));
        }

        var initial = initialState.ToArray();
        if (initial.Length == 0 || !VectorKernels.AllFinite(initial))
        {
            throw new ArgumentException("Supply at least one component and only finite values.", nameof(initialState));
        }

        var size = width * initial.Length;
        double[]? rented = null;
        Span<double> work = size <= 256 ? stackalloc double[size] : (rented = ArrayPool<double>.Shared.Rent(size));
        try
        {
            var solver = new Solver(function, initialTime, initial, finalTime, options, events, cancellationToken);
            var solution = solver.Run(work[..size], stageCount);
            cancellationToken.ThrowIfCancellationRequested();
            return solution;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<double>.Shared.Return(rented);
            }
        }
    }

    private static OdeOptions Validate(OdeOptions options, int dimension, out OdeEvent[] events)
    {
        if (options.Method is < OdeMethod.Euler or > OdeMethod.RK45)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Unknown integration method.");
        }

        if (options.InitialStep < 0 || !double.IsFinite(options.InitialStep) ||
            options.MinStep < 0 || !double.IsFinite(options.MinStep) ||
            !(options.MaxStep > 0) || options.MinStep > options.MaxStep ||
            (options.Method <= OdeMethod.RK4 && options.InitialStep == 0 && double.IsInfinity(options.MaxStep)))
        {
            throw new ArgumentOutOfRangeException(nameof(options),
                "Use valid step magnitudes. Fixed methods need a positive InitialStep or finite MaxStep.");
        }

        if (options.MaxSteps <= 0 || options.MaxEvaluations <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Work limits must be positive.");
        }

        if (!options.AbsoluteTolerances.IsEmpty && options.AbsoluteTolerances.Length != dimension)
        {
            throw new ArgumentException("Supply one absolute tolerance per component.", nameof(options));
        }

        if (!double.IsFinite(options.AbsoluteTolerance) || options.AbsoluteTolerance < 0 ||
            !double.IsFinite(options.RelativeTolerance) || options.RelativeTolerance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Tolerances must be finite and non-negative.");
        }

        // Validate the same snapshots the solver will use, even for caller-backed memory or lists.
        if (!options.AbsoluteTolerances.IsEmpty)
        {
            options = options with { AbsoluteTolerances = options.AbsoluteTolerances.ToArray() };
        }

        var toleranceCount = options.AbsoluteTolerances.IsEmpty ? 1 : dimension;
        for (var i = 0; i < toleranceCount; i++)
        {
            var absolute = AbsoluteTolerance(options, i);
            if (!double.IsFinite(absolute) || absolute < 0 || (absolute == 0 && options.RelativeTolerance == 0))
            {
                throw new ArgumentOutOfRangeException(nameof(options),
                    "Use finite non-negative tolerances with at least one positive per component.");
            }
        }

        ArgumentNullException.ThrowIfNull(options.Events, nameof(options));
        events = options.Events.ToArray();
        foreach (var item in events)
        {
            if (item?.Function is null || item.Direction is < OdeEventDirection.Any or > OdeEventDirection.Falling)
            {
                throw new ArgumentException("Supply an event function and a valid direction.", nameof(options));
            }
        }

        return options;
    }

    private static double AbsoluteTolerance(OdeOptions options, int i) =>
        options.AbsoluteTolerances.IsEmpty ? options.AbsoluteTolerance : options.AbsoluteTolerances.Span[i];

    private static int StageCount(OdeMethod method) => method switch
    {
        OdeMethod.Euler => 1,
        OdeMethod.Midpoint => 2,
        OdeMethod.RK4 or OdeMethod.RK23 => 4,
        _ => 7,
    };

    // A weighted slope can be smaller than the least subnormal even when
    // multiplying it by the time interval gives a normal increment. Shift
    // tiny rows up by an exact power of two and compensate on the time side.
    // Inspect only the stages already written, independently for each component.
    // The long stage methods would otherwise exhaust the JIT's inlining budget before their last rows.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static (double Up, double Down) SlopeFactors(ReadOnlySpan<double> stages, int n, int i, int count) =>
        Math.Abs(stages[i]) >= s_tinySlope ? (1, 1) : CheckRemainingSlopes(stages, n, i, count);

    private static (double Up, double Down) CheckRemainingSlopes(ReadOnlySpan<double> stages, int n, int i, int count)
    {
        for (var j = 1; j < count; j++)
        {
            if (Math.Abs(stages[j * n + i]) >= s_tinySlope)
            {
                return (1, 1);
            }
        }

        // 128 bits cover the 52 subnormal bits plus headroom for the
        // embedded error differences and the continuous extension.
        return (s_slopeBoost, 1 / s_slopeBoost);
    }

    // Combines stages for whole vectors of components from the first and returns the first component left
    // for the scalar row. Each lane repeats the scalar row with the same operations in the same order, so
    // it gives the same bits. Without fused multiply-add instructions, the vectors would emulate each one in
    // software. Small systems skip the call, and the loop stays out of line, so that the scalar rows keep
    // their inlined helpers.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CombineVectors<TRow>(ReadOnlySpan<double> stages, ReadOnlySpan<double> y, double h,
        Span<double> output) where TRow : IStageRow =>
        y.Length >= VectorKernels.MinimumLength && Vector.IsHardwareAccelerated
            && (Fma.IsSupported || AdvSimd.Arm64.IsSupported)
            ? CombineVectorRows<TRow>(stages, y, h, output) : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int CombineVectorRows<TRow>(ReadOnlySpan<double> stages, ReadOnlySpan<double> y, double h,
        Span<double> output) where TRow : IStageRow
    {
        var n = y.Length;
        var i = 0;
        for (; i <= n - Vector<double>.Count; i += Vector<double>.Count)
        {
            var (up, step) = SlopeFactors(stages, n, i, TRow.Stages, h);
            TRow.Combine(stages, n, i, up, step, new Vector<double>(y[i..])).CopyTo(output[i..]);
        }

        return i;
    }

    // SlopeFactors for the components from i to i + Vector<double>.Count - 1, with the step multiplied by
    // Down. Multiplying by one changes nothing.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector<double> Up, Vector<double> Step) SlopeFactors(ReadOnlySpan<double> stages, int n, int i,
        int count, double h)
    {
        var tiny = new Vector<double>(s_tinySlope);
        var step = new Vector<double>(h);
        var steep = Vector.GreaterThanOrEqual(Vector.Abs(Stage(stages, n, 0, i)), tiny);
        if (Vector.EqualsAll(steep, Vector<long>.AllBitsSet))
        {
            return (Vector<double>.One, step);
        }

        return SlopeFactors(stages, n, i, count, step, steep);
    }

    private static (Vector<double> Up, Vector<double> Step) SlopeFactors(ReadOnlySpan<double> stages, int n, int i,
        int count, Vector<double> step, Vector<long> steep)
    {
        var tiny = new Vector<double>(s_tinySlope);
        for (var j = 1; j < count; j++)
        {
            steep |= Vector.GreaterThanOrEqual(Vector.Abs(Stage(stages, n, j, i)), tiny);
        }

        var up = Vector.ConditionalSelect(steep, Vector<double>.One, new Vector<double>(s_slopeBoost));
        var down = Vector.ConditionalSelect(steep, Vector<double>.One, new Vector<double>(1 / s_slopeBoost));
        return (up, step * down);
    }

    // Stage index, zero for k1, of the components from i.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Stage(ReadOnlySpan<double> stages, int n, int index, int i) =>
        new(stages[(index * n + i)..]);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Slope(ReadOnlySpan<double> stages, int n, int index, int i, Vector<double> up) =>
        Stage(stages, n, index, i) * up;

    // One row of a Runge–Kutta step for a vector of components.
    private interface IStageRow
    {
        // The number of stages that SlopeFactors inspects for the row.
        static abstract int Stages { get; }

        // The step is already multiplied by the down factor of each lane.
        static abstract Vector<double> Combine(ReadOnlySpan<double> stages, int n, int i, Vector<double> up,
            Vector<double> step, Vector<double> y);
    }

    private sealed class Solver(OdeFunction function, double start, double[] initial, double target, OdeOptions options,
        OdeEvent[] events, CancellationToken cancellationToken)
    {
        private readonly OdeHistory? _history = options.DenseOutput ? new(start, initial.Length) : null;
        private readonly OdeEventTracker? _events = events.Length == 0 ? null : new(events, initial.Length, cancellationToken);
        private int _accepted;
        private int _rejected;
        private int _evaluations;
        private double? _lastErrorNorm;

        // Every stage and the initial step estimate use the same counter and cancellation check.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool EvaluateDerivative(double time, ReadOnlySpan<double> y, Span<double> derivative)
        {
            if (!VectorKernels.AllFinite(y))
            {
                return false;
            }

            // A partially written derivative must never reuse an earlier stage or pooled data.
            derivative.Fill(double.NaN);
            cancellationToken.ThrowIfCancellationRequested();
            _evaluations++;
            function(time, y, derivative);
            return VectorKernels.AllFinite(derivative);
        }

        internal OdeSolution Run(Span<double> work, int stageCount)
        {
            var n = initial.Length;
            var y = work[..n];
            var next = work.Slice(n, n);
            var scratch = work.Slice(2 * n, n);
            var stages = work.Slice(3 * n, stageCount * n);
            var coefficients = work[((3 + stageCount) * n)..];
            initial.CopyTo(y);

            var t = start;
            var status = _events?.Start(t, y) ?? OdeStatus.Converged;
            if (status != OdeStatus.Converged || t == target)
            {
                return Finish(t, y, status);
            }

            var adaptive = options.Method is OdeMethod.RK23 or OdeMethod.RK45;
            var step = options.InitialStep;
            if (adaptive)
            {
                if (!EvaluateDerivative(t, y, stages[..n]))
                {
                    return Finish(t, y, OdeStatus.NonFiniteDerivative);
                }

                if (step == 0)
                {
                    if (_evaluations == options.MaxEvaluations)
                    {
                        return Finish(t, y, OdeStatus.EvaluationLimit);
                    }

                    status = InitialStep(this, t, target, y, stages[..n], scratch, next, options, out step);
                    if (status != OdeStatus.Converged)
                    {
                        return Finish(t, y, status);
                    }
                }
            }
            else if (step == 0)
            {
                step = options.MaxStep;
            }

            step = Math.Clamp(step, options.MinStep, options.MaxStep);
            // Both adaptive methods already have the first slope at the start of each attempt.
            var calls = adaptive ? stageCount - 1 : stageCount;
            var direction = Math.Sign(target - start);
            // Rounding can move successive grid points apart or together by one spacing of doubles. Adjusting those
            // steps to the bounds would let the grid drift and leave a remainder at the end. Where the spacing is
            // not small beside the step, the bounds stay strict.
            var origin = Math.Max(Math.Abs(start), Math.Abs(target));
            var spacing = origin - Math.BitDecrement(origin);
            var rounding = adaptive ? 0
                : Math.Max(Math.ScaleB(step, -30), spacing <= Math.ScaleB(step, -10) ? spacing : 0);
            // Rounding in the ends or the step, such as 1/3, can leave a tiny remainder past the last grid point.
            var gridEnd = (Math.Abs(target - start) - rounding) / step;
            var longest = options.MaxStep + rounding;
            var shortest = options.MinStep - rounding;
            var retry = false;
            var finite = true;
            var failures = 0;
            var failedAt = double.NaN;
            var failedFrom = start;
            while (t != target)
            {
                if (_accepted + _rejected == options.MaxSteps)
                {
                    return Finish(t, y, OdeStatus.StepLimit);
                }

                if (options.MaxEvaluations - _evaluations < calls)
                {
                    return Finish(t, y, OdeStatus.EvaluationLimit);
                }

                var remaining = Math.Abs(target - t);
                // Anchor fixed steps at the initial time to avoid accumulating time drift.
                var end = adaptive ? t + direction * step
                    : Math.FusedMultiplyAdd(direction * step, _accepted + 1, start);
                if ((adaptive ? step >= remaining : _accepted + 1 >= gridEnd) ||
                    (direction > 0 ? end >= target : end <= target))
                {
                    end = target;
                }

                if (adaptive && end == t)
                {
                    end = direction > 0 ? Math.BitIncrement(t) : Math.BitDecrement(t);
                }

                // Adding a bound can round in either direction at large time origins.
                // Move inward by one representable time if the rounded endpoint is outside.
                if (direction * (end - t) > longest)
                {
                    end = t + direction * options.MaxStep;
                    if (direction * (end - t) > options.MaxStep)
                    {
                        end = direction > 0 ? Math.BitDecrement(end) : Math.BitIncrement(end);
                    }
                }
                else if (end != target && direction * (end - t) < shortest)
                {
                    end = remaining <= options.MinStep ? target : t + direction * options.MinStep;
                    if (end != target && direction * (end - t) < options.MinStep)
                    {
                        end = direction > 0 ? Math.BitIncrement(end) : Math.BitDecrement(end);
                    }
                }

                var h = end - t;
                if (!(direction * h > 0) || Math.Abs(h) > longest ||
                    (end != target && Math.Abs(h) < shortest))
                {
                    return Finish(t, y, finite ? OdeStatus.StepSizeUnderflow : OdeStatus.NonFiniteDerivative);
                }

                var error = 0.0;
                status = adaptive
                    ? AdaptiveStep(options.Method, this, t, end, y, next, stages, scratch, options, out error)
                    : FixedStep(options.Method, this, t, end, y, next, stages, scratch);
                // An unsuccessful attempt can start another trial without advancing time.
                cancellationToken.ThrowIfCancellationRequested();
                // The adaptive endpoint derivative already checked the proposed state.
                finite = status == OdeStatus.Converged && (adaptive ? !double.IsNaN(error) : VectorKernels.AllFinite(next));
                if (!finite)
                {
                    if (!adaptive)
                    {
                        return Finish(t, y, OdeStatus.NonFiniteDerivative);
                    }

                    // A trial stage can leave the domain although the solution stays inside. Shorten the step.
                    error = double.PositiveInfinity;
                }

                if (adaptive)
                {
                    // Bound step changes and prevent growth immediately after a rejection.
                    var exponent = options.Method == OdeMethod.RK23 ? -1.0 / 3 : -0.2;
                    var factor = error == 0 ? 10 : Math.Clamp(0.9 * Math.Pow(error, exponent), 0.2, 10);
                    if (error > 1)
                    {
                        _rejected++;
                        // At the edge of the domain, a step too short to change the state succeeds, and the next
                        // ones grow until one fails again. Stop when that repeats almost without progress.
                        if (!finite && t != failedAt)
                        {
                            failedAt = t;
                            if (failures++ % FailureRun == 0)
                            {
                                if (failures > 1 && Math.Abs(t - failedFrom) < LeastProgress * remaining)
                                {
                                    return Finish(t, y, OdeStatus.NonFiniteDerivative);
                                }

                                failedFrom = t;
                            }
                        }

                        step = Math.Max(Math.Max(options.MinStep, TimeSpacing(t, target)), Math.Abs(h) * factor);
                        // A retry must have room for a distinct endpoint at or above MinStep.
                        var shorter = direction > 0 ? Math.BitDecrement(end) : Math.BitIncrement(end);
                        step = Math.Min(step, Math.Abs(shorter - t));

                        if (step < options.MinStep || step == 0 || step >= Math.Abs(h))
                        {
                            return Finish(t, y, finite ? OdeStatus.StepSizeUnderflow : OdeStatus.NonFiniteDerivative);
                        }

                        retry = true;
                        continue;
                    }

                    step = Math.Clamp(Math.Abs(h) * (retry ? Math.Min(1, factor) : factor),
                        options.MinStep, options.MaxStep);
                    retry = false;
                }

                if (_history is not null || _events is not null)
                {
                    // Without dense output, only a step with a crossing needs the polynomial.
                    var prepared = _history is not null;
                    if (prepared)
                    {
                        OdeInterpolation.Prepare(options.Method, stages, coefficients);
                    }

                    if (_events is not null)
                    {
                        status = _events.Accept(t, end, y, next, options.Method, stages, coefficients, prepared);
                        if (status == OdeStatus.TerminalEvent)
                        {
                            var hit = _events.Occurrences[^1];
                            end = hit.Time;
                            hit.State.CopyTo(next);
                        }

                        if (status is not (OdeStatus.Converged or OdeStatus.TerminalEvent) || end == t)
                        {
                            return Finish(t, y, status);
                        }
                    }

                    _history?.Append(end, h, y, coefficients);
                }

                _accepted++;
                if (adaptive)
                {
                    _lastErrorNorm = error;
                    // Only an accepted endpoint derivative can seed the following step.
                    stages.Slice(calls * n, n).CopyTo(stages);
                }

                if (status == OdeStatus.TerminalEvent)
                {
                    return Finish(end, next, status);
                }

                t = end;
                var previous = y;
                y = next;
                next = previous;
            }

            return Finish(t, y, OdeStatus.Converged);
        }

        private OdeSolution Finish(double time, ReadOnlySpan<double> y, OdeStatus status) =>
            new(start, initial, time, y, status, _accepted, _rejected, _evaluations, _lastErrorNorm, _history, _events);
    }
}
