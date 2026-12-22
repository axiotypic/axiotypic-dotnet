// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Solves non-stiff ordinary differential equations from an initial condition.</summary>
public static partial class Ode
{
    private static readonly OdeOptions s_default = new();
    private static readonly double s_tinySlope = Math.ScaleB(1, -900);
    private static readonly double s_slopeBoost = Math.ScaleB(1, 128);

    /// <summary>Integrate a scalar equation dy/dt = function(t, y) forward or backward in time.</summary>
    public static OdeSolution Solve(Func<double, double, double> function, double initialTime, double initialValue,
        double finalTime, OdeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(function);
        if (!double.IsFinite(initialValue))
        {
            throw new ArgumentOutOfRangeException(nameof(initialValue));
        }

        return Solve((t, y, dy) => dy[0] = function(t, y[0]), initialTime, [initialValue], finalTime, options);
    }

    /// <summary>Integrate a system from a nonempty initial state. The callback must write all derivatives.</summary>
    /// <remarks>Invalid arguments throw. Inspect the solution status for early termination during integration.</remarks>
    public static OdeSolution Solve(OdeFunction function, double initialTime, ReadOnlySpan<double> initialState,
        double finalTime, OdeOptions? options = null)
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

        if (initialState.IsEmpty || !IsFinite(initialState))
        {
            throw new ArgumentException("Supply at least one component and only finite values.", nameof(initialState));
        }

        options ??= s_default;
        Validate(options, initialState.Length);
        if (!options.AbsoluteTolerances.IsEmpty)
        {
            options = options with { AbsoluteTolerances = options.AbsoluteTolerances.ToArray() };
        }

        // Two states, scratch, seven stages and one interpolation block per component.
        var size = checked((10 + OdeInterpolation.Width) * initialState.Length);
        double[]? rented = null;
        Span<double> work = size <= 256 ? stackalloc double[size] : (rented = ArrayPool<double>.Shared.Rent(size));
        try
        {
            return new Solver(function, initialTime, initialState.ToArray(), finalTime, options).Run(work[..size]);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<double>.Shared.Return(rented);
            }
        }
    }

    private static void Validate(OdeOptions options, int dimension)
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

        for (var i = 0; i < dimension; i++)
        {
            var absolute = AbsoluteTolerance(options, i);
            if (!double.IsFinite(absolute) || absolute < 0 || (absolute == 0 && options.RelativeTolerance == 0))
            {
                throw new ArgumentOutOfRangeException(nameof(options),
                    "Use finite non-negative tolerances with at least one positive per component.");
            }
        }

        ArgumentNullException.ThrowIfNull(options.Events);
        foreach (var item in options.Events)
        {
            if (item?.Function is null || item.Direction is < OdeEventDirection.Any or > OdeEventDirection.Falling)
            {
                throw new ArgumentException("Supply an event function and a valid direction.", nameof(options));
            }
        }
    }

    private static double AbsoluteTolerance(OdeOptions options, int i) =>
        options.AbsoluteTolerances.IsEmpty ? options.AbsoluteTolerance : options.AbsoluteTolerances.Span[i];

    internal static bool IsFinite(ReadOnlySpan<double> values)
    {
        foreach (var value in values)
        {
            if (!double.IsFinite(value))
            {
                return false;
            }
        }

        return true;
    }

    // A weighted slope can be smaller than the least subnormal even when
    // multiplying it by the time interval gives a normal increment. Shift
    // tiny rows up by an exact power of two and compensate on the time side.
    // Inspect only the stages already written, independently for each component.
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

    private static bool EvaluateDerivative(OdeFunction function, double time, ReadOnlySpan<double> y,
        Span<double> derivative, ref int evaluations)
    {
        if (!IsFinite(y))
        {
            return false;
        }

        // A partially written derivative must never reuse an earlier stage or pooled data.
        derivative.Fill(double.NaN);
        evaluations++;
        function(time, y, derivative);
        return IsFinite(derivative);
    }

    private sealed class Solver(OdeFunction function, double start, double[] initial, double target, OdeOptions options)
    {
        private readonly OdeHistory? _history = options.DenseOutput ? new(start) : null;
        private readonly OdeEventTracker? _events = options.Events.Count == 0
            ? null : new([.. options.Events], initial.Length);
        private int _accepted;
        private int _rejected;
        private int _evaluations;
        private double? _lastErrorNorm;

        internal OdeSolution Run(Span<double> work)
        {
            var n = initial.Length;
            var y = work[..n];
            var next = work.Slice(n, n);
            var scratch = work.Slice(2 * n, n);
            var stages = work.Slice(3 * n, 7 * n);
            var coefficients = work[(10 * n)..];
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
                if (!EvaluateDerivative(function, t, y, stages[..n], ref _evaluations))
                {
                    return Finish(t, y, OdeStatus.NonFiniteDerivative);
                }

                if (step == 0)
                {
                    if (_evaluations == options.MaxEvaluations)
                    {
                        return Finish(t, y, OdeStatus.EvaluationLimit);
                    }

                    status = InitialStep(function, t, target, y, stages[..n], scratch, next, options,
                        ref _evaluations, out step);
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
            var calls = options.Method switch
            {
                OdeMethod.Euler => 1,
                OdeMethod.Midpoint => 2,
                OdeMethod.RK4 => 4,
                OdeMethod.RK23 => 3,
                _ => 6,
            };
            var direction = Math.Sign(target - start);
            // A rounded step such as 1/3 can leave a sub-ulp remainder at the last grid point.
            var gridEnd = Math.BitDecrement(Math.Abs(target - start) / step);
            var retry = false;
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

                // Adding a bound can round in either direction at large time origins.
                // Move inward by one representable time if the rounded endpoint is outside.
                if (direction * (end - t) > options.MaxStep)
                {
                    end = t + direction * options.MaxStep;
                    if (direction * (end - t) > options.MaxStep)
                    {
                        end = direction > 0 ? Math.BitDecrement(end) : Math.BitIncrement(end);
                    }
                }
                else if (end != target && direction * (end - t) < options.MinStep)
                {
                    end = remaining <= options.MinStep ? target : t + direction * options.MinStep;
                    if (end != target && direction * (end - t) < options.MinStep)
                    {
                        end = direction > 0 ? Math.BitIncrement(end) : Math.BitDecrement(end);
                    }
                }

                var h = end - t;
                if (!(direction * h > 0) || Math.Abs(h) > options.MaxStep ||
                    (end != target && Math.Abs(h) < options.MinStep))
                {
                    return Finish(t, y, OdeStatus.StepSizeUnderflow);
                }

                var error = 0.0;
                status = adaptive
                    ? AdaptiveStep(options.Method, function, t, end, y, next, stages, scratch, options,
                        ref _evaluations, out error)
                    : FixedStep(options.Method, function, t, end, y, next, stages, scratch, ref _evaluations);
                if (status != OdeStatus.Converged || !IsFinite(next) || double.IsNaN(error))
                {
                    return Finish(t, y, OdeStatus.NonFiniteDerivative);
                }

                if (adaptive)
                {
                    // Bound step changes and prevent growth immediately after a rejection.
                    var exponent = options.Method == OdeMethod.RK23 ? -1.0 / 3 : -0.2;
                    var factor = error == 0 ? 10 : Math.Clamp(0.9 * Math.Pow(error, exponent), 0.2, 10);
                    if (error > 1)
                    {
                        _rejected++;
                        step = Math.Max(options.MinStep, Math.Abs(h) * factor);
                        // A retry must have room for a distinct endpoint at or above MinStep.
                        var shorter = direction > 0 ? Math.BitDecrement(end) : Math.BitIncrement(end);
                        step = Math.Min(step, Math.Abs(shorter - t));

                        if (step < options.MinStep || step == 0 || step >= Math.Abs(h))
                        {
                            return Finish(t, y, OdeStatus.StepSizeUnderflow);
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
                    OdeInterpolation.Prepare(options.Method, stages, coefficients);
                    if (_events is not null)
                    {
                        status = _events.Accept(t, end, y, next, coefficients);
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
