// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// One chain uses the driver's initialization, stream and warm-up. Only the retained transition varies.
internal sealed class OrbitChain
{
    private readonly Philox _rng;
    private readonly Counter? _counter;
    private readonly WalnutsTrajectory? _adaptive;
    private LeapfrogState _state;

    internal OrbitChain(Target target, NutsOptions settings, int chain, bool adaptive, bool count,
        CancellationToken token)
    {
        _rng = InferenceStreams.Create(settings.Seed, InferenceOperation.Fit, 0, chain);
        _counter = count ? new Counter(target.Model) : null;
        ILogDensity model = _counter is null ? target.Model : _counter;
        var integrator = new LeapfrogIntegrator(model);
        var start = NutsSampler.DrawStart(model, integrator, _rng, chain, null, token);
        Starts = Calls;
        Warm = NutsWarmup.RunChain(start, _rng, settings, MassAdaptationMode.Position, out _, token);
        WarmupCalls = Calls - Starts;
        _state = Warm.State;
        if (adaptive)
        {
            _adaptive = new WalnutsTrajectory(Warm.Trajectory, OrbitTrial.Range, OrbitTrial.Refinements);
        }
    }

    internal NutsWarmupResult Warm { get; }
    internal List<double[]> Positions { get; } = [];
    internal List<double> Energies { get; } = [];
    internal OrbitWork Work { get; } = new();
    internal long Calls => _counter?.Calls ?? 0;
    internal long Nonfinite => _counter?.NonfiniteCalls ?? 0;
    internal long Starts { get; }
    internal long WarmupCalls { get; }
    internal long FixedSteps { get; private set; }
    internal int Divergences { get; private set; }
    internal int FailedIntervals { get; private set; }
    internal int DepthHits { get; private set; }
    internal int RejectedSubtrees { get; private set; }

    internal void Draw(CancellationToken token)
    {
        if (_adaptive is null)
        {
            var next = Warm.Trajectory.Transition(_state, _rng, token);
            _state = next.State;
            FixedSteps += next.LeapfrogSteps;
            Divergences += next.Termination == NutsTermination.Divergence ? 1 : 0;
            DepthHits += next.Termination == NutsTermination.MaximumDepth ? 1 : 0;
        }
        else
        {
            var next = _adaptive.Transition(_state, _rng, Work, token);
            _state = next.State;
            FailedIntervals += next.Stop == OrbitStop.InvalidInterval ? 1 : 0;
            RejectedSubtrees += next.Stop == OrbitStop.Subtree ? 1 : 0;
            DepthHits += next.Stop == OrbitStop.MaximumDepth ? 1 : 0;
        }

        Positions.Add(_state.Position.ToArray());
        Energies.Add(_state.Hamiltonian);
    }

    internal bool SamePath(OrbitChain other)
    {
        if (Warm.Trajectory.StepSize != other.Warm.Trajectory.StepSize ||
            !Warm.Trajectory.Integrator.InverseMass.SequenceEqual(other.Warm.Trajectory.Integrator.InverseMass) ||
            Warm.LeapfrogSteps != other.Warm.LeapfrogSteps || Warm.Divergences != other.Warm.Divergences ||
            Warm.MaximumDepthHits != other.Warm.MaximumDepthHits || Warm.MassUpdates != other.Warm.MassUpdates ||
            FixedSteps != other.FixedSteps || Divergences != other.Divergences ||
            FailedIntervals != other.FailedIntervals || DepthHits != other.DepthHits ||
            RejectedSubtrees != other.RejectedSubtrees || !Work.Equals(other.Work) ||
            !Energies.SequenceEqual(other.Energies))
        {
            return false;
        }

        for (var i = 0; i < Positions.Count; i++)
        {
            if (!Positions[i].AsSpan().SequenceEqual(other.Positions[i]))
            {
                return false;
            }
        }

        return true;
    }

    internal double EnergyDiagnostic()
    {
        if (Energies.Count < 2)
        {
            return double.NaN;
        }

        var mean = Energies.Average();
        var spread = 0.0;
        var changes = 0.0;
        for (var i = 0; i < Energies.Count; i++)
        {
            var delta = Energies[i] - mean;
            spread += delta * delta;
            if (i > 0)
            {
                var change = Energies[i] - Energies[i - 1];
                changes += change * change;
            }
        }

        return changes / spread;
    }
}
