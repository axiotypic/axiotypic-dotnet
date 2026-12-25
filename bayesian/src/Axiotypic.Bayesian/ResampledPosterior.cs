// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Global systematic resampling of the unsmoothed joint weights.</summary>
/// <param name="Seed">Seed used for selection and any subsequent moves.</param>
/// <param name="Particles">Total number of equally weighted particles across all chains.</param>
/// <param name="DistinctAncestors">Number of different weighted proposal rows selected.</param>
public sealed record ResamplingDiagnostics(ulong Seed, int Particles, int DistinctAncestors);

/// <summary>Diagnostics of the new transitions, separate from the original sampler and the weight check.</summary>
/// <remarks><c>StepSize</c> is the step of every recorded move, whether the caller fixed it or the call tuned it.</remarks>
public sealed record MoveDiagnostics(int MovesPerParticle, double StepSize, int MaxDepth, long Transitions,
    long Divergences, long MaximumDepthHits, double MeanAcceptance, double ParentAcceptanceRate, int DistinctParents)
{
    /// <summary>Gets the number of finite-weight proposals outside the numerical domain of the NUTS target.</summary>
    public int RejectedStarts { get; internal init; }

    /// <summary>Gets the fraction of raw selection mass excluded by the conditional target check.</summary>
    public double RejectedMass { get; internal init; }

    /// <summary>Gets how the call chose the step size and the scales, or null if the caller fixed the step size.</summary>
    /// <remarks>With a fixed step size every new parameter has a scale of one.</remarks>
    public MoveTuning? Tuning { get; internal init; }
}

/// <summary>Equally weighted particles after resampling and optional conditional MCMC sweeps.</summary>
/// <remarks>Chain indices partition the storage. They do not describe consecutive Markov transitions.</remarks>
public sealed partial class ResampledPosterior : ParameterDraws
{
    internal ResampledPosterior(UpdatedPosterior source, PosteriorVariable[] variables, ulong seed,
        int[] ancestors, MoveDiagnostics? moves, int[]? finalSources = null)
        : base(source.Seed, variables, source.Parameters, source: source, resampled: true, moves: moves?.MovesPerParticle ?? 0)
    {
        OriginalFit = source.OriginalFit;
        UpdateDiagnostics = source.UpdateDiagnostics;
        Ancestors = Array.AsReadOnly(ancestors);
        var selected = Array.ConvertAll(ancestors, source.RowId);
        // The row numbers can come from a file.
        ResamplingDiagnostics = new(seed, ancestors.Length, selected.Distinct(SeededEqualityComparer<int>.Instance).Count());
        RowIds = moves is null ? selected : null;
        Lineage = new ParticleLineage(finalSources ?? Array.ConvertAll(ancestors, source.SourceId));
        MoveDiagnostics = moves;
    }

    private ResampledPosterior(ResampledPosterior source, PosteriorVariable[] variables)
        : base(source.Seed, variables, source.Parameters, source: source)
    {
        OriginalFit = source.OriginalFit;
        UpdateDiagnostics = source.UpdateDiagnostics;
        ResamplingDiagnostics = source.ResamplingDiagnostics;
        MoveDiagnostics = source.MoveDiagnostics;
        Ancestors = source.Ancestors;
    }

    /// <summary>Gets the original NUTS posterior, or null for an update from the prior and for draws from a file.</summary>
    public Posterior? OriginalFit { get; }
    /// <summary>Gets the weight check before resampling. Its warning still applies to the weighted estimate.</summary>
    public UpdateDiagnostics UpdateDiagnostics { get; }
    /// <summary>Gets the selection seed and the diversity of the selected rows.</summary>
    public ResamplingDiagnostics ResamplingDiagnostics { get; }
    /// <summary>Gets the transition diagnostics, or null for selection without moves.</summary>
    public MoveDiagnostics? MoveDiagnostics { get; }
    /// <summary>Gets the selected pre-move proposal indices, flattened in chain-major order.</summary>
    public IReadOnlyList<int> Ancestors { get; }

    /// <summary>Keeps selected variables with the same particle order and diagnostics.</summary>
    public ResampledPosterior Keep(params string[] names)
        => new(this, Select(names));
}

// Each particle can have multiple copies, potentially in different output chains.
// Compact their fitted source IDs so the next weight check can sum their masses.
internal sealed class ParticleLineage
{
    internal ParticleLineage(int[] sources)
    {
        Groups = sources;
        var ids = new Dictionary<int, int>();
        for (var i = 0; i < sources.Length; i++)
        {
            if (!ids.TryGetValue(sources[i], out var id))
            {
                id = ids.Count;
                ids.Add(sources[i], id);
            }

            Groups[i] = id;
        }

        Counts = new int[ids.Count];
        foreach (var id in Groups)
        {
            Counts[id]++;
        }
    }

    internal int[] Groups { get; }
    internal int[] Counts { get; }
}

public sealed partial class UpdatedPosterior
{
    /// <summary>Systematically resamples the raw weights across all chains, once per original draw.</summary>
    /// <remarks>Restores equal weights. Replicating a row cannot recover missing support.</remarks>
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

    internal int[] SelectAncestors(ulong seed, CancellationToken token, double[]? selectionLogs = null)
    {
        token.ThrowIfCancellationRequested();
        var rng = InferenceStreams.Create(seed, InferenceOperation.Resample, UpdateCount, 0);
        var distribution = new ParticleDistribution(this, selectionLogs);
        return distribution.Systematic(checked(Chains * UpdateDiagnostics.OriginalDraws), rng, token);
    }
}

// Smoothing is for estimation. Both selection and the fitted-index proposal use raw mass.
// Systematic resampling follows Douc, Cappé and Moulines (2005), section 2.4, https://arxiv.org/abs/cs/0507025.
internal sealed class ParticleDistribution
{
    private readonly double[] _cumulative;

    internal ParticleDistribution(ParameterDraws source, double[]? selectionLogs = null)
    {
        var logs = selectionLogs ?? source.Importance?.Raw;
        var peak = logs?.Max() ?? 0;
        _cumulative = new double[checked(source.Chains * source.Draws)];
        var total = 0.0;
        var correction = 0.0;
        for (var i = 0; i < _cumulative.Length; i++)
        {
            var weight = logs is null ? 1 : Math.Exp(logs[i] - peak);
            if (weight > 0)
            {
                var increment = weight - correction;
                var next = total + increment;
                correction = (next - total) - increment;
                total = next;
            }

            _cumulative[i] = total;
        }
    }

    // Strict upper bounds skip zero-weight rows even at an exact boundary.
    internal int Sample(IRandomSource rng)
    {
        var target = Math.Min(rng.NextDouble() * _cumulative[^1], Math.BitDecrement(_cumulative[^1]));
        var low = 0;
        var high = _cumulative.Length - 1;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (_cumulative[middle] <= target)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    internal int[] Systematic(int count, IRandomSource rng, CancellationToken token)
    {
        var selected = new int[count];
        var start = rng.NextDouble();
        var spacing = _cumulative[^1] / count;
        var last = Math.BitDecrement(_cumulative[^1]);
        var index = 0;
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var target = Math.Min((i + start) * spacing, last);
            while (_cumulative[index] <= target)
            {
                index++;
            }

            selected[i] = index;
        }

        return selected;
    }
}
