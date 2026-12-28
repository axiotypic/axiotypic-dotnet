// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Numerics.DifferentialEquations;

internal sealed class OdeEventTracker
{
    // Let Brent take steps of about one spacing. A smaller tolerance can round a
    // secant step back to its starting point and force repeated bisections.
    private static readonly ScalarSolverOptions s_rootOptions = new()
    {
        AbsoluteTolerance = 0,
        RelativeTolerance = DoubleConstants.MachineEpsilon,
        // Close to time zero, a bracket can take over 1,000 bisections to become that narrow.
        MaxIterations = 5000,
        MaxEvaluations = 5000,
    };

    private readonly OdeEvent[] _events;
    private readonly CancellationToken _cancellationToken;
    private readonly double[] _values;
    private readonly (double Time, int Index)[] _crossings;
    private readonly double[] _sample;
    private double[]? _start;
    private double[]? _polynomial;
    private bool _firstStep = true;

    internal OdeEventTracker(OdeEvent[] events, int dimension, CancellationToken cancellationToken)
    {
        _events = events;
        _cancellationToken = cancellationToken;
        _values = new double[events.Length];
        _crossings = new (double, int)[events.Length];
        _sample = new double[dimension];
    }

    internal List<OdeEventOccurrence> Occurrences { get; } = [];

    internal OdeStatus Start(double time, ReadOnlySpan<double> y)
    {
        for (var i = 0; i < _events.Length; i++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            _values[i] = _events[i].Function(time, y);
            if (!double.IsFinite(_values[i]))
            {
                return OdeStatus.NonFiniteEvent;
            }
        }

        // Directed initial events need the sign at the first accepted endpoint.
        var stop = false;
        for (var i = 0; i < _events.Length; i++)
        {
            if (_values[i] == 0 && _events[i].Direction == OdeEventDirection.Any)
            {
                Occurrences.Add(new(i, time, y));
                stop |= _events[i].IsTerminal;
            }
        }

        return stop ? OdeStatus.TerminalEvent : OdeStatus.Converged;
    }

    // Fills coefficients from the stages at the first crossing unless they are already prepared.
    internal OdeStatus Accept(double t, double end, ReadOnlySpan<double> y, ReadOnlySpan<double> next,
        OdeMethod method, ReadOnlySpan<double> stages, Span<double> coefficients, bool prepared)
    {
        var forward = end > t;
        var count = 0;
        var copied = false;
        for (var i = 0; i < _events.Length; i++)
        {
            var previous = _values[i];
            _cancellationToken.ThrowIfCancellationRequested();
            var current = _events[i].Function(end, next);
            if (!double.IsFinite(current))
            {
                return OdeStatus.NonFiniteEvent;
            }

            _values[i] = current;
            if (!Crosses(previous, current, _events[i].Direction))
            {
                continue;
            }

            double time;
            if (previous == 0 || current == 0)
            {
                time = previous == 0 ? t : end;
            }
            else
            {
                if (!prepared)
                {
                    OdeInterpolation.Prepare(method, stages, coefficients);
                    prepared = true;
                }

                var status = Locate(_events[i].Function, t, end, previous, current, y, coefficients, copied, out time);
                if (status != OdeStatus.Converged)
                {
                    return status;
                }

                copied = true;
            }

            // Sort in integration order and break simultaneous ties by declaration order.
            _crossings[count++] = (forward ? time : -time, i);
        }

        _firstStep = false;
        if (count == 0)
        {
            return OdeStatus.Converged;
        }

        var hits = _crossings.AsSpan(0, count);
        hits.Sort();
        var previousCount = Occurrences.Count;
        var stop = false;
        foreach (var (key, index) in hits)
        {
            var time = forward ? key : -key;
            if (stop && time != Occurrences[^1].Time)
            {
                break;
            }

            if (time != t && time != end)
            {
                OdeInterpolation.Evaluate(time - t, end - t, y, coefficients, _sample);
            }

            var state = time == t ? y : time == end ? next : _sample;
            Occurrences.Add(new(index, time, state));
            stop |= _events[index].IsTerminal;
        }

        // A directed initial hit can precede one recorded in Start. A refined root can also
        // round to the previous endpoint. Sort only the shared time, without repeated list insertions.
        if (previousCount > 0 && Occurrences[previousCount - 1].Time == Occurrences[previousCount].Time)
        {
            var first = previousCount - 1;
            var last = previousCount + 1;
            while (first > 0 && Occurrences[first - 1].Time == t)
            {
                first--;
            }

            while (last < Occurrences.Count && Occurrences[last].Time == t)
            {
                last++;
            }

            CollectionsMarshal.AsSpan(Occurrences)[first..last].Sort(static (a, b) => a.EventIndex.CompareTo(b.EventIndex));
        }

        return stop ? OdeStatus.TerminalEvent : OdeStatus.Converged;
    }

    private bool Crosses(double previous, double current, OdeEventDirection direction)
    {
        // Treat a zero at a shared endpoint as belonging to the step arriving
        // there, including when several consecutive endpoints are all zero.
        if (previous == 0)
        {
            return _firstStep && ((current > 0 && direction == OdeEventDirection.Rising)
                || (current < 0 && direction == OdeEventDirection.Falling));
        }

        return previous < 0
            ? current >= 0 && direction != OdeEventDirection.Falling
            : current <= 0 && direction != OdeEventDirection.Rising;
    }

    private OdeStatus Locate(OdeEventFunction function, double t, double end, double left, double right,
        ReadOnlySpan<double> y, ReadOnlySpan<double> coefficients, bool copied, out double time)
    {
        // Brent accepts a delegate. All brackets in this step share the same polynomial.
        var start = _start ??= new double[y.Length];
        var polynomial = _polynomial ??= new double[coefficients.Length];
        if (!copied)
        {
            y.CopyTo(start);
            coefficients.CopyTo(polynomial);
        }

        var root = RootFinding.Brent(Residual, Math.Min(t, end), Math.Max(t, end), s_rootOptions);
        time = root.X;
        if (!root.Converged)
        {
            return root.Status == SolverStatus.NonFiniteValue ? OdeStatus.NonFiniteEvent : OdeStatus.EventLocationFailed;
        }

        // At a power of two or near the subnormal range, the final bracket can still
        // contain one representable time. It may be the exact crossing.
        var interior = Math.BitIncrement(root.LowerBound);
        if (interior < root.UpperBound)
        {
            var value = Residual(interior);
            if (!double.IsFinite(value))
            {
                return OdeStatus.NonFiniteEvent;
            }

            // A sample on the same side of zero excludes the reported endpoint from the narrower bracket.
            if ((value < 0) == (root.Value < 0) || Math.Abs(value) < Math.Abs(root.Value))
            {
                time = interior;
            }
        }

        return OdeStatus.Converged;

        double Residual(double time)
        {
            if (time == t || time == end)
            {
                return time == t ? left : right;
            }

            OdeInterpolation.Evaluate(time - t, end - t, start, polynomial, _sample);
            // A time-only event could otherwise accept a root with an overflowing state.
            _cancellationToken.ThrowIfCancellationRequested();
            return VectorKernels.AllFinite(_sample) ? function(time, _sample) : double.NaN;
        }
    }
}
