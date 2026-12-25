// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;

namespace Axiotypic.Numerics.DifferentialEquations;

/// <summary>Reason integration stopped. A failed solve retains its last accepted state.</summary>
public enum OdeStatus
{
    /// <summary>The requested final time was reached.</summary>
    Converged,
    /// <summary>A terminal event was reached.</summary>
    TerminalEvent,
    /// <summary>The step attempt limit was reached.</summary>
    StepLimit,
    /// <summary>Insufficient derivative calls remain for the next step or initialization.</summary>
    EvaluationLimit,
    /// <summary>No permitted, representable step can make progress at the requested accuracy.</summary>
    StepSizeUnderflow,
    /// <summary>
    /// A derivative, intermediate state or step result was non-finite. An adaptive method first shortens the step,
    /// and stops when it can go no shorter or hardly advances.
    /// </summary>
    NonFiniteDerivative,
    /// <summary>An event function or the state interpolated during event location was non-finite.</summary>
    NonFiniteEvent,
    /// <summary>A bracketed event could not be located.</summary>
    EventLocationFailed,
}

/// <summary>A located event and a snapshot of its state.</summary>
public sealed class OdeEventOccurrence
{
    private readonly double[] _state;

    internal OdeEventOccurrence(int eventIndex, double time, ReadOnlySpan<double> state)
    {
        EventIndex = eventIndex;
        Time = time;
        _state = state.ToArray();
    }

    /// <summary>Zero-based index in the supplied events.</summary>
    public int EventIndex { get; }

    /// <summary>Time at which the event was located.</summary>
    public double Time { get; }

    /// <summary>Interpolated state at the event.</summary>
    public ReadOnlySpan<double> State => _state;
}

/// <summary>Solution of an initial-value problem, with optional continuous interpolation.</summary>
public sealed class OdeSolution
{
    private readonly double[] _initial;
    private readonly double[] _final;
    private readonly OdeHistory? _history;

    internal OdeSolution(double initialTime, double[] initial, double finalTime, ReadOnlySpan<double> final,
        OdeStatus status, int accepted, int rejected, int evaluations, double? lastErrorNorm,
        OdeHistory? history, OdeEventTracker? tracker)
    {
        InitialTime = initialTime;
        _initial = initial;
        FinalTime = finalTime;
        _final = final.ToArray();
        Status = status;
        AcceptedSteps = accepted;
        RejectedSteps = rejected;
        Evaluations = evaluations;
        LastErrorNorm = lastErrorNorm;
        _history = history;
        // The solve has finished. Transfer the list without exposing it through ICollection.SyncRoot.
        Events = tracker is null ? [] : ReadOnlyListCollection.CreateUnsafe(tracker.Occurrences);
    }

    /// <summary>Initial time.</summary>
    public double InitialTime { get; }

    /// <summary>Last time reached, including an early stop.</summary>
    public double FinalTime { get; }

    /// <summary>State at FinalTime.</summary>
    public ReadOnlySpan<double> FinalState => _final;

    /// <summary>Value at FinalTime for a scalar problem.</summary>
    /// <exception cref="InvalidOperationException">The problem is a system.</exception>
    public double FinalValue => _final.Length == 1 ? _final[0]
        : throw new InvalidOperationException("Use FinalState for systems.");

    /// <summary>Reason for termination.</summary>
    public OdeStatus Status { get; }

    /// <summary>Whether the target time or a terminal event was reached.</summary>
    public bool Succeeded => Status is OdeStatus.Converged or OdeStatus.TerminalEvent;

    /// <summary>Number of accepted steps, including a step shortened by an event.</summary>
    public int AcceptedSteps { get; }

    /// <summary>Number of trials rejected by adaptive error control.</summary>
    public int RejectedSteps { get; }

    /// <summary>Number of derivative calls, excluding event callbacks.</summary>
    public int Evaluations { get; }

    /// <summary>Scaled RMS local error estimate for the last accepted adaptive step, before any event truncation.</summary>
    public double? LastErrorNorm { get; }

    /// <summary>Located events in integration order.</summary>
    public IReadOnlyList<OdeEventOccurrence> Events { get; }

    /// <summary>Initial and accepted times in integration order. Empty when dense output is disabled.</summary>
    public ReadOnlySpan<double> StepTimes => _history is null ? [] : CollectionsMarshal.AsSpan(_history.Times);

    /// <summary>Evaluate a scalar solution inside the interval reached.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The time is outside the interval reached.</exception>
    /// <exception cref="InvalidOperationException">The problem is a system, or the time is between the initial and final
    /// times and the solve did not keep dense output.</exception>
    public double Evaluate(double time)
    {
        if (_final.Length != 1)
        {
            throw new InvalidOperationException("Supply a destination for systems.");
        }

        Span<double> value = stackalloc double[1];
        Evaluate(time, value);
        return value[0];
    }

    /// <summary>Write the interpolated state at one time without calling the derivative again.</summary>
    /// <exception cref="ArgumentException">The destination is shorter than the state.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The time is outside the interval reached.</exception>
    /// <exception cref="InvalidOperationException">The time is between the initial and final times, and the solve
    /// did not keep dense output.</exception>
    public void Evaluate(double time, Span<double> destination)
    {
        if (destination.Length < _final.Length)
        {
            throw new ArgumentException("Supply one destination element per component.", nameof(destination));
        }

        CheckTime(time, nameof(time));
        EvaluateCore(time, destination[.._final.Length]);
    }

    /// <summary>Write one contiguous state per requested time, in the order supplied.</summary>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the times.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A time is outside the interval reached.</exception>
    /// <exception cref="InvalidOperationException">A time is between the initial and final times, and the solve
    /// did not keep dense output.</exception>
    public void Evaluate(ReadOnlySpan<double> times, Span<double> destination)
    {
        if (times.Length > destination.Length / _final.Length || times.Overlaps(destination))
        {
            throw new ArgumentException("Supply disjoint space for one state per time.", nameof(destination));
        }

        foreach (var time in times)
        {
            CheckTime(time, nameof(times));
        }

        foreach (var time in times)
        {
            EvaluateCore(time, destination[.._final.Length]);
            destination = destination[_final.Length..];
        }
    }

    private void CheckTime(double time, string name)
    {
        if (!double.IsFinite(time) || time < Math.Min(InitialTime, FinalTime) || time > Math.Max(InitialTime, FinalTime))
        {
            throw new ArgumentOutOfRangeException(name, "The time is outside the interval reached.");
        }

        if (_history is null && time != InitialTime && time != FinalTime)
        {
            throw new InvalidOperationException("Enable dense output to evaluate intermediate times.");
        }
    }

    private void EvaluateCore(double time, Span<double> destination)
    {
        if (time == InitialTime)
        {
            _initial.CopyTo(destination);
        }
        else if (time == FinalTime)
        {
            _final.CopyTo(destination);
        }
        else
        {
            _history!.Evaluate(time, destination);
        }
    }
}

// A step stores its length, the state at its start and its polynomial. The polynomial spans the original step even if
// a terminal event shortened the interval on which it is valid. A single growing array would be copied each time it
// fills and would end with unused space, so small steps share a block and large steps get one each.
internal sealed class OdeHistory
{
    private const int BlockLength = 128;

    private readonly List<double[]> _blocks = [];
    private readonly int _dimension;
    private readonly int _width;
    private readonly int _stepsPerBlock;

    internal OdeHistory(double initialTime, int dimension)
    {
        _dimension = dimension;
        _width = 1 + (1 + OdeInterpolation.Width) * dimension;
        _stepsPerBlock = Math.Max(1, BlockLength / _width);
        Times = [initialTime];
    }

    internal List<double> Times { get; }

    internal void Append(double time, double h, ReadOnlySpan<double> state, ReadOnlySpan<double> coefficients)
    {
        var index = Times.Count - 1;
        if (index % _stepsPerBlock == 0)
        {
            _blocks.Add(new double[_stepsPerBlock * _width]);
        }

        var step = Step(index);
        step[0] = h;
        state.CopyTo(step[1..]);
        coefficients.CopyTo(step[(1 + _dimension)..]);
        Times.Add(time);
    }

    internal void Evaluate(double time, Span<double> destination)
    {
        var forward = Times[^1] > Times[0];
        var lo = 0;
        var hi = Times.Count - 1;
        while (lo + 1 < hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (forward ? time >= Times[mid] : time <= Times[mid])
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        ReadOnlySpan<double> step = Step(lo);
        var state = step.Slice(1, _dimension);
        if (time == Times[lo])
        {
            state.CopyTo(destination);
            return;
        }

        OdeInterpolation.Evaluate(time - Times[lo], step[0], state, step[(1 + _dimension)..], destination);
    }

    private Span<double> Step(int index) =>
        _blocks[index / _stepsPerBlock].AsSpan(index % _stepsPerBlock * _width, _width);
}
