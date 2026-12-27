// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;

namespace Axiotypic.Bayesian;

/// <summary>What the position of a row says about the rows near it.</summary>
internal enum RowOrder
{
    /// <summary>The rows of a chain are the steps of its sampler, in order.</summary>
    Steps,

    /// <summary>Each chain selected from its own draws. R-hat can compare the chains, but copies need not be neighbors.</summary>
    SelectedWithinChains,

    /// <summary>The selection ran across all chains, so they can share ancestors.</summary>
    SelectedAcrossChains,
}

/// <summary>Named variables with a common set of joint chain and draw indices.</summary>
public closed class DrawSet
{
    private readonly Dictionary<string, VariableDraws> _lookup;

    internal ImportanceWeights? Importance { get; }

    internal RowOrder Order { get; }

    internal bool ParticleRows => Order != RowOrder.Steps;

    // F# ignores closed, so only the constructor keeps other assemblies from deriving there.
    private protected DrawSet(VariableDraws[] variables, ImportanceWeights? importance = null, RowOrder order = RowOrder.Steps)
    {
        Importance = importance;
        Order = order;
        if (importance is not null || ParticleRows)
        {
            variables = Array.ConvertAll(variables, v => v.WithEstimation(importance?.Normalized, order));
        }

        Variables = Array.AsReadOnly(variables);
        _lookup = variables.ToDictionary(v => v.Name, StringComparer.Ordinal);
    }

    /// <summary>Gets the number of chains, one for independent prior draws.</summary>
    public int Chains => Variables[0].Chains;
    /// <summary>Gets the number of draws per chain.</summary>
    public int Draws => Variables[0].DrawsPerChain;
    /// <summary>Gets the variables in declaration order within each kind.</summary>
    public IReadOnlyList<VariableDraws> Variables { get; }
    /// <summary>Gets a named variable using ordinal matching.</summary>
    public VariableDraws this[string name] => _lookup[name];

    internal VariableDraws? FindVariable(string name) => _lookup.GetValueOrDefault(name);

    private protected VariableDraws[] Select(string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Length == 0 || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            throw new ArgumentException("Select one or more distinct variable names.", nameof(names));
        }

        return Array.ConvertAll(names, name => this[name]);
    }

    /// <summary>Gets the paired values at one retained chain and draw index.</summary>
    public JointDraw GetDraw(int chain, int draw)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chain, Chains);
        ArgumentOutOfRangeException.ThrowIfNegative(draw);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(draw, Draws);
        return new JointDraw(this, chain, draw);
    }

    /// <summary>Estimates the probability of a joint event without losing within-draw dependence.</summary>
    public double Probability(Func<JointDraw, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var weights = Importance?.Normalized;
        var chains = Chains;
        var draws = Draws;
        var mass = new EventMass(weights?.Length ?? 0);
        long count = 0;
        for (var c = 0; c < chains; c++)
        {
            for (var d = 0; d < draws; d++)
            {
                if (weights is null)
                {
                    count += predicate(new JointDraw(this, c, d)) ? 1 : 0;
                }
                else
                {
                    var weight = weights[c * draws + d];
                    if (weight > 0)
                    {
                        mass.Add(weight, predicate(new JointDraw(this, c, d)));
                    }
                }
            }
        }

        return weights is null ? count / ((double)chains * draws) : mass.Probability;
    }

    /// <summary>Summarizes all elements with equal-tailed intervals and diagnostics for the current weights.</summary>
    public IReadOnlyList<ElementSummary> Summary(double level = 0.9)
    {
        // Every element has the same draw order and count, so all can share the normal scores of the ranks.
        var knownScores = Variables[0].CreateRankCache();
        return Variables.SelectMany(v => v.Summaries(level, knownScores)).ToArray();
    }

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
        VariableDraws.ValidateDestination(destination, [Chains, Draws]);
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
public closed partial class ParameterDraws : DrawSet
{
    // F# ignores closed, so only the constructors keep other assemblies from deriving there.
    private protected ParameterDraws(ulong seed, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters,
        ImportanceWeights? importance = null, ParameterDraws? source = null, RowOrder? selection = null, int moves = 0)
        : base(variables, importance, selection ?? source?.Order ?? RowOrder.Steps)
    {
        Seed = seed;
        Parameters = parameters;
        MoveCount = checked((source?.MoveCount ?? 0) + moves);
        Lineage = source?.Lineage;
        AppliedUpdates = source?.AppliedUpdates ?? ImmutableStack<object>.Empty;
        Sampler = source?.Sampler;
        Import = source?.Import;
        IsReloaded = source?.IsReloaded == true;
        KnownParameterCount = source?.KnownParameterCount ?? 0;
        // A new conditional parameter makes a new joint proposal. An ordinary reweight
        // or a variable selection keeps the identity of each existing row.
        RowIds = source?.Parameters.Count == parameters.Count ? source.RowIds : null;
    }

    // Share only the identities of applied batches, so predictions can check earlier updates
    // without keeping their draw buffers alive. A saved file cannot identify a live batch.
    internal ImmutableStack<object> AppliedUpdates { get; private protected init; } = ImmutableStack<object>.Empty;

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
        var particle = index / (Draws / OriginalDraws);
        return Lineage?.Groups[particle] ?? particle;
    }

    /// <summary>Gets the settings and transitions of the original NUTS run, or null if there is no record of one.</summary>
    /// <remarks>
    /// Draws that began with the prior had no such run. For imported draws, <see cref="Import"/> has what the file says about it.
    /// </remarks>
    public SamplerDiagnostics? Sampler { get; private protected init; }

    /// <summary>Gets the cumulative number of MCMC sweeps per particle across updates.</summary>
    /// <remarks>It includes <see cref="ImportedRun.MoveCount"/>, and no moves that an import does not know about.</remarks>
    public int MoveCount { get; }

    /// <summary>Gets the user seed for the original draws.</summary>
    public ulong Seed { get; }
    internal IReadOnlyList<ModelParameter> Parameters { get; }
}

/// <summary>Independent draws from the declared priors and derived quantities, before conditioning on data.</summary>
public sealed class PriorDraws : ParameterDraws
{
    internal PriorDraws(ulong seed, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters)
        : base(seed, variables, parameters) { }

    internal PriorDraws(SavedDraws saved) : base(saved) { }
}

/// <summary>Conditional means or replicated observations in their source's joint draw order.</summary>
public sealed class Predictions : DrawSet
{
    internal Predictions(ParameterDraws source, ulong? seed, VariableDraws[] variables)
        : base(variables, source.Importance, source.Order) => (Source, Seed) = (source, seed);

    /// <summary>Gets the parameter draws used for this prediction.</summary>
    public ParameterDraws Source { get; }
    /// <summary>Gets the seed for group or observation simulation, or null for deterministic predictions.</summary>
    public ulong? Seed { get; }
}
