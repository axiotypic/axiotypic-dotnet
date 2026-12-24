// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Bayesian;

/// <summary>Named variables with a common set of joint chain and draw indices.</summary>
public abstract class DrawSet
{
    private readonly Dictionary<string, PosteriorVariable> _lookup;

    internal ImportanceWeights? Importance { get; }

    internal bool ParticleRows { get; }

    private protected DrawSet(PosteriorVariable[] variables, ImportanceWeights? importance = null, bool particleRows = false)
    {
        Importance = importance;
        ParticleRows = particleRows;
        if (importance is not null || particleRows)
        {
            variables = Array.ConvertAll(variables, v => v.WithEstimation(importance?.Normalized, particleRows));
        }

        Variables = Array.AsReadOnly(variables);
        _lookup = variables.ToDictionary(v => v.Name, StringComparer.Ordinal);
    }

    /// <summary>Gets the number of chains, one for independent prior draws.</summary>
    public int Chains => Variables[0].Chains;
    /// <summary>Gets the number of draws per chain.</summary>
    public int Draws => Variables[0].DrawsPerChain;
    /// <summary>Gets the variables in declaration order within each kind.</summary>
    public IReadOnlyList<PosteriorVariable> Variables { get; }
    /// <summary>Gets a named variable using ordinal matching.</summary>
    public PosteriorVariable this[string name]
    {
        get
        {
            CheckIncluded(name);
            return _lookup[name];
        }
    }

    // Explains why a variable that the model declares is not here.
    private protected virtual void CheckIncluded(string name)
    {
    }

    private protected PosteriorVariable[] Select(string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Length == 0 || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            throw new ArgumentException("Select one or more distinct variable names.", nameof(names));
        }

        return Array.ConvertAll(names, name => this[name]);
    }

    /// <summary>Gets the paired values at one retained chain and draw index.</summary>
    public PosteriorDraw GetDraw(int chain, int draw)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, Chains);
        ArgumentOutOfRangeException.ThrowIfNegative(draw);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(draw, Draws);
        return new PosteriorDraw(this, chain, draw);
    }

    /// <summary>Estimates the probability of a joint event without losing within-draw dependence.</summary>
    public double Probability(Func<PosteriorDraw, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var count = 0.0;
        for (var c = 0; c < Chains; c++)
        {
            for (var d = 0; d < Draws; d++)
            {
                var weight = Importance?.Normalized[c * Draws + d] ?? 1;
                if (weight > 0 && predicate(new PosteriorDraw(this, c, d)))
                {
                    count += weight;
                }
            }
        }

        return Importance is null ? count / ((double)Chains * Draws) : Math.Clamp(count, 0, 1);
    }

    /// <summary>Summarizes all elements with equal-tailed intervals and diagnostics for the current weights.</summary>
    public IReadOnlyList<ElementSummary> Summary(double level = 0.9) =>
        Variables.SelectMany(v => v.Summaries(level)).ToArray();

    /// <summary>Exports normalized weights in chain-major order.</summary>
    public double[] Weights()
    {
        if (Importance is not null)
        {
            return Importance.Normalized.ToArray();
        }

        var weights = new double[checked(Chains * Draws)];
        Array.Fill(weights, 1.0 / weights.Length);
        return weights;
    }

    /// <summary>Writes normalized weights to a [chain, draw] tensor.</summary>
    public void CopyWeightsTo(TensorSpan<double> destination)
    {
        PosteriorVariable.ValidateDestination(destination, [Chains, Draws]);
        var weight = 1.0 / ((double)Chains * Draws);
        for (var i = 0; i < Chains; i++)
        {
            for (var j = 0; j < Draws; j++)
            {
                destination[i, j] = Importance?.Normalized[i * Draws + j] ?? weight;
            }
        }
    }
}

/// <summary>Joint parameter draws accepted as a source for prediction.</summary>
public abstract partial class ParameterDraws : DrawSet
{
    private protected ParameterDraws(ulong seed, PosteriorVariable[] variables, IReadOnlyList<ParameterBlock> parameters,
        ImportanceWeights? importance = null, ParameterDraws? source = null, bool resampled = false, int moves = 0)
        : base(variables, importance, resampled || source?.ParticleRows == true)
    {
        Seed = seed;
        Parameters = parameters;
        MoveCount = checked((source?.MoveCount ?? 0) + moves);
        Lineage = source?.Lineage;
        Sampler = source?.Sampler;
        IsReloaded = source?.IsReloaded == true;
        KnownParameterCount = source?.KnownParameterCount ?? 0;
        // A new conditional parameter makes a new joint proposal. An ordinary reweight
        // or a variable selection keeps the identity of each existing row.
        RowIds = source?.Parameters.Count == parameters.Count ? source.RowIds : null;
    }

    // Whether these draws, or those that they were made from, came from a file.
    internal bool IsReloaded { get; private protected init; }

    // How many parameters the original model has at least, if the draws came from a file. An update can add parameters,
    // and a file with updated draws does not say which ones, so the number is 0 for such a file.
    internal int KnownParameterCount { get; private protected init; }
    internal ParticleLineage? Lineage { get; private protected init; }
    internal int[]? RowIds { get; private protected init; }
    internal int RowId(int index) => RowIds?[index] ?? index;

    // Expansion repeats each original particle consecutively within its chain.
    internal int SourceId(int index)
    {
        var particle = Importance is null ? index : index / (Draws / Importance.OriginalDraws);
        return Lineage?.Groups[particle] ?? particle;
    }

    /// <summary>Gets the settings and transitions of the original NUTS run, or null for draws that began with the prior.</summary>
    public SamplerDiagnostics? Sampler { get; private protected init; }

    /// <summary>Gets the cumulative number of MCMC sweeps per particle across updates.</summary>
    public int MoveCount { get; }

    /// <summary>Gets the user seed for the original draws.</summary>
    public ulong Seed { get; }
    internal IReadOnlyList<ParameterBlock> Parameters { get; }
}

/// <summary>Independent draws from the declared priors and derived quantities, before conditioning on data.</summary>
public sealed class PriorDraws : ParameterDraws
{
    internal PriorDraws(ulong seed, PosteriorVariable[] variables, IReadOnlyList<ParameterBlock> parameters)
        : base(seed, variables, parameters) { }

    internal PriorDraws(SavedDraws saved) : base(saved) { }
}

/// <summary>Conditional means or replicated observations in their source's joint draw order.</summary>
/// <remarks>
/// A response without a mean, such as data with a <see cref="HalfCauchy"/> distribution, is not among the predicted
/// means. <see cref="DrawSet.Variables"/> and <see cref="DrawSet.Summary"/> leave it out. Asking for it by name throws
/// <see cref="InvalidOperationException"/> with the reason. A simulation includes it.
/// </remarks>
public sealed class Predictions : DrawSet
{
    // The name of each response that was left out, with the reason.
    private readonly (string Name, string Reason)[] _withoutMean;

    internal Predictions(ParameterDraws source, ulong? seed, PosteriorVariable[] variables,
        (string Name, string Reason)[]? withoutMean = null)
        : base(variables, source.Importance, source.ParticleRows) =>
        (Source, Seed, _withoutMean) = (source, seed, withoutMean ?? []);

    private protected override void CheckIncluded(string name) => CheckMean(_withoutMean, name);

    internal static void CheckMean((string Name, string Reason)[] withoutMean, string? name)
    {
        foreach (var (omitted, reason) in withoutMean)
        {
            if (omitted == name)
            {
                throw new InvalidOperationException($"The predictions leave out '{name}'. {reason}");
            }
        }
    }

    /// <summary>Gets the parameter draws used for this prediction.</summary>
    public ParameterDraws Source { get; }
    /// <summary>Gets the seed for group or observation simulation, or null for deterministic predictions.</summary>
    public ulong? Seed { get; }
}
