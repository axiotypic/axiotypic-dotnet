// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class UpdatedPosterior
{
    /// <summary>Systematically resamples the raw weights across all chains, once per original draw.</summary>
    /// <remarks>
    /// The result gives each selected row equal weight. Draws with high weight can appear many times and
    /// draws with low weight can disappear. Copies add no new information about regions the sampler missed.
    /// </remarks>
    public ResampledPosterior Resample(ulong? seed = null, CancellationToken cancellationToken = default)
    {
        var key = seed ?? UpdateDiagnostics.Seed;
        var ancestors = SelectAncestors(key, cancellationToken);
        var draws = UpdateDiagnostics.OriginalDraws;
        var variables = Variables.Select(v => v.EmptyCopy(draws)).ToArray();
        for (var i = 0; i < ancestors.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (chain, draw) = Math.DivRem(i, draws);
            for (var j = 0; j < variables.Length; j++)
            {
                variables[j].CopyRowFrom(Variables[j], ancestors[i], chain, draw);
            }
        }

        return new ResampledPosterior(this, variables, key, ancestors, null);
    }

    // The eligible weights differ from the raw ones where a draw cannot start a move.
    internal int[] SelectAncestorsByChain(ulong seed, double[]? eligible, CancellationToken token)
    {
        var draws = UpdateDiagnostics.OriginalDraws;
        var ancestors = new int[checked(Chains * draws)];
        for (var c = 0; c < Chains; c++)
        {
            token.ThrowIfCancellationRequested();
            var distribution = new ParticleDistribution(this, eligible, c);
            if (distribution.IsEmpty)
            {
                var row = Array.FindIndex(Importance!.Raw, c * Draws, Draws, weight => !double.IsNegativeInfinity(weight));
                throw new InvalidOperationException($"Chain {c} has no valid draw to start its moves from. " + (row < 0
                    ? "All its draws have zero weight."
                    : $"No finite conditional starting state. First rejection at chain {c}, draw {row - (c * Draws)}."));
            }

            var rng = InferenceStreams.Create(seed, InferenceOperation.Resample, UpdateCount, c);
            distribution.Systematic(draws, rng, token).CopyTo(ancestors, c * draws);
        }

        return ancestors;
    }

    private int[] SelectAncestors(ulong seed, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var rng = InferenceStreams.Create(seed, InferenceOperation.Resample, UpdateCount, 0);
        var distribution = new ParticleDistribution(this);
        return distribution.Systematic(checked(Chains * UpdateDiagnostics.OriginalDraws), rng, token);
    }
}
