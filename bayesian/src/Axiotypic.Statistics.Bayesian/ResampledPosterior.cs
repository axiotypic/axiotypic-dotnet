// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Equally weighted particles after resampling and optional conditional MCMC sweeps.</summary>
/// <remarks>
/// <para>
/// A particle is one complete set of parameter values. Selecting a particle copies
/// all of its variables together, preserving relationships among them. A larger number
/// of copies alone cannot improve coverage of the original distribution.
/// </para>
/// The draws of a chain are not consecutive Markov transitions, so the effective sample size is undefined. R-hat is
/// defined only if <see cref="HasSeparateChains"/> is true.
/// </remarks>
public sealed partial class ResampledPosterior : ParameterDraws
{
    internal ResampledPosterior(UpdatedPosterior source, VariableDraws[] variables, ulong seed,
        int[] ancestors, MoveDiagnostics? moves, int[]? finalSources = null, bool separateChains = false)
        : base(source.Seed, variables, source.Parameters, source: source,
            selection: separateChains ? RowOrder.SelectedWithinChains : RowOrder.SelectedAcrossChains,
            moves: moves?.MovesPerParticle ?? 0)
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

    private ResampledPosterior(ResampledPosterior source, VariableDraws[] variables)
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
    /// <summary>Gets whether there are several chains that share no draws, so that R-hat can compare them.</summary>
    /// <remarks>
    /// <see cref="UpdateModel.ResampleAndMove"/> keeps the chains of its source apart. <see cref="UpdatedPosterior.Resample"/>
    /// selects across all chains, so its draws and any draws made from them have no separate chains.
    /// </remarks>
    public bool HasSeparateChains => Order == RowOrder.SelectedWithinChains;
    /// <summary>Gets a sentence that says why R-hat is undefined for every variable, or null.</summary>
    /// <remarks>A variable whose draws are all equal also has no R-hat.</remarks>
    public string? RHatUnavailableReason => HasSeparateChains
        ? Draws < 4 ? "R-hat is undefined because it needs at least four draws in each chain." : null
        : Chains == 1 ? "R-hat is undefined because the draws have only one chain."
        : "R-hat is undefined because Resample selected across all chains, so copies of one draw can be in several of them.";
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

// Smoothing is for estimation. Both selection and the fitted-index proposal use raw mass.
// Systematic resampling follows Douc, Cappé and Moulines (2005), section 2.4, https://arxiv.org/abs/cs/0507025.
internal sealed class ParticleDistribution
{
    private readonly double[] _cumulative;
    private readonly int _first;

    // With a chain, only its draws have mass, and the table holds no others. The largest weight of the chain sets the scale.
    internal ParticleDistribution(ParameterDraws source, double[]? selectionLogs = null, int? chain = null)
    {
        _first = (chain ?? 0) * source.Draws;
        _cumulative = new double[chain is null ? checked(source.Chains * source.Draws) : source.Draws];
        var logs = (selectionLogs ?? source.Importance?.Raw) is { } all ? all.AsSpan(_first, _cumulative.Length) : [];
        var peak = logs.IsEmpty ? 0 : TensorPrimitives.Max(logs);
        var total = 0.0;
        var correction = 0.0;
        for (var i = 0; i < _cumulative.Length; i++)
        {
            var weight = logs.IsEmpty ? 1 : double.IsNegativeInfinity(peak) ? 0 : Math.Exp(logs[i] - peak);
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

    internal bool IsEmpty => _cumulative[^1] == 0;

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

        return _first + low;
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

            selected[i] = _first + index;
        }

        return selected;
    }
}
