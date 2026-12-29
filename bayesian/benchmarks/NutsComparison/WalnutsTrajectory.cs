// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Sampling;

// Private experiment. Keep trial counts and termination reasons separate from fixed-step NUTS.
internal enum OrbitStop { Turning, Subtree, MaximumDepth, InvalidInterval }

internal readonly record struct OrbitDraw(LeapfrogState State, OrbitStop Stop, int Depth);

internal sealed record OrbitWork
{
    public long Intervals { get; internal set; }
    public long Trials { get; internal set; }
    public long RejectedTrials { get; internal set; }
    public long LimitFailures { get; internal set; }
    public long FinerFailures { get; internal set; }
    public long ReverseFailures { get; internal set; }
    public long NonfiniteTrials { get; internal set; }
    public long Microsteps { get; internal set; }
    public long ReverseChecks { get; internal set; }
    public long ReverseSteps { get; internal set; }
    public long UnequalProbabilities { get; internal set; }
    public long ZeroWeights { get; internal set; }
}

// Bou-Rabee et al., WALNUTS, Appendix A. https://www.jmlr.org/papers/volume27/25-1452/25-1452.pdf
// Use the dyadic successor in a bounded version of the randomized two-point law from section 4.1.
internal sealed class WalnutsTrajectory
{
    private readonly NutsTrajectory _settings;
    private readonly double _range;
    private readonly int _limit;

    internal WalnutsTrajectory(NutsTrajectory settings, double energyRange, int maxRefinements)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxRefinements);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxRefinements, 10);
        if (!(energyRange > 0 && double.IsFinite(energyRange)))
        {
            throw new ArgumentOutOfRangeException(nameof(energyRange));
        }

        _settings = settings;
        _range = energyRange;
        _limit = 1 << maxRefinements;
        if (0.5 * (settings.StepSize / _limit) == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "The finest half step must be positive.");
        }
    }

    internal OrbitDraw Transition(LeapfrogState previous, IRandomSource rng, OrbitWork work, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Build(_settings.RefreshMomentum(previous, rng), rng, work, token);
    }

    internal readonly record struct Point(LeapfrogState State, double LogWeight);
    private readonly record struct Tree(Point Left, Point Right, LeapfrogState Selected, double LogWeight)
    {
        internal Point Edge(bool forward) => forward ? Right : Left;
    }

    // Listing 1. Only a completed extension can replace the previous choice. A turn on the full
    // doubling ends expansion after selection, while a turn inside the extension discards that half.
    internal OrbitDraw Build(LeapfrogState start, IRandomSource rng, OrbitWork work, CancellationToken token)
    {
        if (start.Integrator != _settings.Integrator)
        {
            throw new ArgumentException("The state belongs to another integrator.", nameof(start));
        }

        token.ThrowIfCancellationRequested();
        var origin = new Point(start, 0);
        var orbit = new Tree(origin, origin, start, 0);
        for (var depth = 0; depth < _settings.MaxDepth; depth++)
        {
            var forward = rng.NextDouble() < 0.5;
            if (Grow(orbit.Edge(forward), depth, forward, rng, work, out var stop, token) is not { } extension)
            {
                return new(orbit.Selected, stop, depth);
            }

            orbit = Join(orbit, extension, forward, rng, doubling: true);
            if (Turns(orbit.Left, orbit.Right))
            {
                return new(orbit.Selected, OrbitStop.Turning, depth + 1);
            }
        }

        return new(orbit.Selected, OrbitStop.MaximumDepth, _settings.MaxDepth);
    }

    // Listing 3. Check every balanced subtree as it finishes, keeping only its ends and one draw.
    private Tree? Grow(Point edge, int depth, bool forward, IRandomSource rng, OrbitWork work,
        out OrbitStop stop, CancellationToken token)
    {
        if (depth == 0)
        {
            stop = OrbitStop.InvalidInterval;
            return Advance(edge, forward, rng, work, token) is { } point
                ? new Tree(point, point, point.State, point.LogWeight) : null;
        }

        if (Grow(edge, depth - 1, forward, rng, work, out stop, token) is not { } near ||
            Grow(near.Edge(forward), depth - 1, forward, rng, work, out stop, token) is not { } far)
        {
            return null;
        }

        if (Turns(forward ? near.Left : far.Left, forward ? far.Right : near.Right))
        {
            stop = OrbitStop.Subtree;
            return null;
        }

        return Join(near, far, forward, rng, doubling: false);
    }

    // Listing 2 tests endpoint velocities against the time-ordered displacement.
    private bool Turns(Point left, Point right)
    {
        var mass = _settings.Integrator.InverseMass;
        var a = 0.0;
        var b = 0.0;
        for (var j = 0; j < mass.Length; j++)
        {
            var delta = (right.State.Position[j] - left.State.Position[j]) * mass[j];
            a += delta * left.State.Momentum[j];
            b += delta * right.State.Momentum[j];
        }

        return a < 0 || b < 0;
    }

    // Equations 15–16. Within a proposed half use categorical sampling. At a doubling use
    // min(1, extension / old). A subtree without reverse support cannot supply the selected point.
    private static Tree Join(Tree first, Tree second, bool forward, IRandomSource rng, bool doubling)
    {
        var peak = Math.Max(first.LogWeight, second.LogWeight);
        var total = double.IsNegativeInfinity(peak) ? peak
            : peak + Math.Log(Math.Exp(first.LogWeight - peak) + Math.Exp(second.LogWeight - peak));
        var probability = double.IsNegativeInfinity(second.LogWeight) ? 0
            : Math.Exp(Math.Min(0, second.LogWeight - (doubling ? first.LogWeight : total)));
        var selected = rng.NextDouble() < probability ? second.Selected : first.Selected;
        return new(forward ? first.Left : second.Left, forward ? second.Right : first.Right, selected, total);
    }

    private double Probability(int count, int critical)
    {
        if (count == critical)
        {
            return critical == _limit ? 1 : 2.0 / 3;
        }

        return count == 2 * critical && count <= _limit ? 1.0 / 3 : 0;
    }

    // Listings 4 and 5. Every count covers the same signed interval. Compute the probability of
    // that exact count from the opposite endpoint, without consuming another random choice.
    internal Point? Advance(Point edge, bool forward, IRandomSource rng, OrbitWork work, CancellationToken token)
    {
        work.Intervals++;
        var h = forward ? _settings.StepSize : -_settings.StepSize;
        if (Search(edge.State, h, _limit, work, reverse: false, out var critical, token) is not { } next)
        {
            work.LimitFailures++;
            return null;
        }

        var count = critical;
        if (critical < _limit && rng.NextDouble() >= Probability(critical, critical))
        {
            count *= 2;
            // A failed random refinement rejects this extension. Substituting the successful coarse
            // trial would change the probability law. Apply the same range check in either direction.
            if (Trial(edge.State, h, count, work, reverse: false, token) is not { } finer)
            {
                work.FinerFailures++;
                return null;
            }

            next = finer;
        }

        work.ReverseChecks++;
        if (Search(next, -h, count, work, reverse: true, out var back, token) is null)
        {
            work.ReverseFailures++;
            return null;
        }

        var outward = Probability(count, critical);
        var inward = Probability(count, back);
        if (inward == 0)
        {
            // Equations 13–14 propagate zero to every more distant point on this side.
            work.ZeroWeights++;
            return new(next, double.NegativeInfinity);
        }

        if (inward != outward)
        {
            work.UnequalProbabilities++;
        }

        return new(next, edge.LogWeight - next.EnergyChange(edge.State.Energy) + Math.Log(inward / outward));
    }

    private LeapfrogState? Search(LeapfrogState start, double h, int limit, OrbitWork work, bool reverse,
        out int count, CancellationToken token)
    {
        for (count = 1; count <= limit; count *= 2)
        {
            if (Trial(start, h, count, work, reverse, token) is { } next)
            {
                return next;
            }
        }

        return null;
    }

    // Listing 6. Include the starting energy. Once the range is too wide it cannot shrink again.
    // Restart every candidate from the cached endpoint, even after a partially successful trial.
    private LeapfrogState? Trial(LeapfrogState start, double h, int count, OrbitWork work, bool reverse,
        CancellationToken token)
    {
        var state = start.Copy();
        var low = 0.0;
        var high = 0.0;
        work.Trials++;
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            work.Microsteps++;
            if (reverse)
            {
                work.ReverseSteps++;
            }

            var error = _settings.Integrator.TryStep(state, h / count)
                ? state.EnergyChange(start.Energy) : double.NaN;
            if (!double.IsFinite(error))
            {
                work.NonfiniteTrials++;
                work.RejectedTrials++;
                return null;
            }

            low = Math.Min(low, error);
            high = Math.Max(high, error);
            if (high - low > _range)
            {
                work.RejectedTrials++;
                return null;
            }
        }

        return state;
    }
}
