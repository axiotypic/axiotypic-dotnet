// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Bayesian.Sampling;

// Initialization runs serially. During sampling each worker writes only its own warm-up slot.
internal sealed class SamplingCapture
{
    private List<StartAttempt>[] _attempts = [];
    private WarmupRecord?[] _warmup = [];
    private ImmutableArray<ImmutableArray<double>> _supplied = [];
    private int _workers;
    private int _coordinates;

    internal bool Started => _attempts.Length != 0;

    internal void Begin(int chains, int workers, int coordinates, ImmutableArray<ImmutableArray<double>> supplied)
    {
        _workers = workers;
        _coordinates = coordinates;
        _supplied = supplied;
        _warmup = new WarmupRecord?[chains];
        _attempts = [.. Enumerable.Range(0, chains).Select(_ => new List<StartAttempt>())];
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
