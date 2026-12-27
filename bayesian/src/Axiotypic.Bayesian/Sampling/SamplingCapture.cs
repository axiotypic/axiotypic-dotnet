// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Bayesian.Sampling;

// Initialization runs serially. During sampling each worker writes only its own warm-up slot.
internal sealed class SamplingCapture
{
    private List<StartAttempt>[] _attempts = [];
    private WarmupRecord?[] _warmup = [];
    private ImmutableArray<ImmutableArray<double>> _supplied = [];
    private int _workers;
    private int _coordinates;

    internal bool Started => _attempts.Length != 0;

    internal void Begin(int chains, int workers, int coordinates, IReadOnlyList<double[]>? initialPositions)
    {
        _workers = workers;
        _coordinates = coordinates;
        if (initialPositions is not null)
        {
            var supplied = ImmutableArray.CreateBuilder<ImmutableArray<double>>(chains);
            for (var i = 0; i < chains; i++)
            {
                var position = initialPositions[i];
                if (position is null || position.Length != coordinates || !VectorKernels.AllFinite(position))
                {
                    throw new ArgumentException("Supply one finite position per chain.", nameof(initialPositions));
                }

                supplied.Add([.. position]);
            }

            _supplied = supplied.MoveToImmutable();
        }

        _warmup = new WarmupRecord?[chains];
        _attempts = [.. Enumerable.Range(0, chains).Select(_ => new List<StartAttempt>())];
    }

    internal LeapfrogState Start(LeapfrogIntegrator integrator, int chain, double[] zero)
    {
        var position = _supplied[chain];
        var state = new LeapfrogState(integrator);
        var accepted = integrator.TryStart(state, position.AsSpan(), zero, out var rejection);
        Attempt(chain, position, accepted, rejection);
        if (!accepted)
        {
            throw new ArgumentException(rejection.Process?.FailureMessage
                ?? "The initial log density, gradient and Hamiltonian must all be finite.");
        }

        return state;
    }

    internal void Attempt(int chain, ImmutableArray<double> position, bool accepted, Rejection rejection) =>
        _attempts[chain].Add(new(position, accepted ? StartStatus.Accepted
            : rejection.FiniteDensity ? StartStatus.NonfiniteGradient : StartStatus.NonfiniteDensity));

    internal void Adapted(int chain, NutsWarmupResult warm) =>
        _warmup[chain] = new(warm.InitialStepSize, warm.Trajectory.StepSize,
            [.. warm.Trajectory.Integrator.InverseMass], warm.MassUpdates, warm.MeanAcceptance,
            warm.Divergences, warm.MaximumDepthHits, warm.LeapfrogSteps);

    internal SamplingRecord Finish(NutsOptions options, bool succeeded)
    {
        var chains = ImmutableArray.CreateBuilder<SamplingChainRecord>(options.Chains);
        for (var i = 0; i < options.Chains; i++)
        {
            chains.Add(new([.. _attempts[i]], _warmup[i]));
        }

        return new(new SamplingData(options, _workers, _coordinates, InferenceStreams.Scheme,
            InferenceOperation.Fit, 0, 0, options.Chains, _supplied.IsEmpty ? SamplingData.Generated : SamplingData.Supplied,
            _supplied, chains.MoveToImmutable(), succeeded));
    }
}
