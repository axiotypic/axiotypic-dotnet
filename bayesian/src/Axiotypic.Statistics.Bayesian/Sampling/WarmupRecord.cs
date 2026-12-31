// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Adaptation and diagnostics for discarded transitions only. The final metric is in coordinate order.</summary>
public sealed record WarmupRecord(double InitialStepSize, double StepSize, ImmutableArray<double> InverseMass,
    int MassUpdates, double MeanAcceptance, int Divergences, int MaximumDepthHits, long LeapfrogSteps)
{
    /// <summary>Whether a completed warm-up with these settings can give this record.</summary>
    internal bool IsValid(NutsOptions options, int coordinates)
    {
        // A transition attempts at least one step. Reaching the depth limit requires every doubling.
        var fullTree = NutsTrajectory.CompleteSteps(options.MaxDepth);
        return NutsTrajectory.IsValidStepSize(StepSize) && NutsTrajectory.IsValidStepSize(InitialStepSize)
            && (options.InitialStepSize is not double initial || InitialStepSize == initial)
            && HasValidMass(options, coordinates) && MeanAcceptance is >= 0 and <= 1
            && Divergences >= 0 && MaximumDepthHits >= 0
            && (long)Divergences + MaximumDepthHits <= options.Warmup
            && LeapfrogSteps >= options.Warmup + MaximumDepthHits * (fullTree - 1)
            && LeapfrogSteps <= options.Warmup * fullTree;
    }

    private bool HasValidMass(NutsOptions options, int coordinates)
    {
        if (InverseMass.IsDefault || InverseMass.Length != coordinates)
        {
            return false;
        }

        // The sampler always starts at unit mass. Only a completed window can change it.
        if (!options.AdaptMass || options.Warmup < MassAdaptation.MinimumIterations)
        {
            return MassUpdates == 0 && !InverseMass.AsSpan().ContainsAnyExcept(1.0);
        }

        return MassUpdates > 0 && MassUpdates <= options.Warmup
            && InverseMass.All(value => double.IsFinite(value) && value > 0);
    }
}
