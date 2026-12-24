// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>Joint NUTS draws on the declared scales, including named deterministic outputs.</summary>
public sealed partial class Posterior : ParameterDraws
{
    private Posterior(SamplerDiagnostics sampler, PosteriorVariable[] variables, IReadOnlyList<ParameterBlock> parameters,
        object? densityId) : base(sampler.Options.Seed, variables, parameters)
    {
        DensityId = densityId;
        Sampler = sampler;
    }

    private Posterior(Posterior source, PointwiseLogLikelihood[] logLikelihoods)
        : this(source.Sampler!, [.. source.Variables], source.Parameters, source.DensityId)
    {
        IsReloaded = source.IsReloaded;
        KnownParameterCount = source.KnownParameterCount;
        _logLikelihoods = Array.ConvertAll(logLikelihoods, item => item.For(this));
    }

    internal static Posterior From(NutsSample sample, CompiledModel model, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = sample.Options;
        var variables = new PosteriorVariable[model.Parameters.Count + model.Outputs.Count];
        var i = 0;
        foreach (var block in model.Parameters)
        {
            variables[i++] = new PosteriorVariable(options.Chains, options.Draws, block.Name, block.Length,
                block.Dimension, block.Schema, false);
        }

        CompiledModel.AllocateOutputs(model.Outputs, variables, i, options.Chains, options.Draws);
        var scratch = new double[model.OutputWorkspaceLength];
        foreach (var chain in sample.Chains)
        {
            for (var draw = 0; draw < options.Draws; draw++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var position = chain.Position(draw);
                for (var j = 0; j < model.Parameters.Count; j++)
                {
                    var block = model.Parameters[j];
                    variables[j].Store(chain.Index, draw, position.Slice(block.Offset, block.Length), block.Transform);
                }

                model.EvaluateOutputs(position, scratch, variables, chain.Index, draw, model.Parameters.Count);
            }
        }

        var sampler = new SamplerDiagnostics(options, sample.Chains.Select(c => c.RetainedDiagnostics).ToArray());
        return new Posterior(sampler, variables, model.Parameters, model.DensityId);
    }

    // Null after a reload. A file cannot show that a new model has the same priors and data.
    internal object? DensityId { get; }

    /// <summary>Gets the sampling settings.</summary>
    public NutsOptions Options => Sampler!.Options;
    /// <summary>Gets the diagnostics of retained transitions in one chain.</summary>
    public ReadOnlySpan<NutsDrawDiagnostics> Statistics(int chain) => Sampler!.Statistics(chain);
    /// <summary>Gets the number of divergent retained transitions, excluding warm-up.</summary>
    public int Divergences => Sampler!.Divergences;
    /// <summary>Gets the number of retained transitions stopped by the depth limit.</summary>
    public int MaximumDepthHits => Sampler!.MaximumDepthHits;
    /// <inheritdoc cref="SamplerDiagnostics.Ebfmi"/>
    public double Ebfmi(int chain) => Sampler!.Ebfmi(chain);

    /// <summary>Selects variables in the supplied order without changing the joint draw indices.</summary>
    public Posterior Keep(params string[] names)
        => new(Sampler!, Select(names), Parameters, DensityId) { IsReloaded = IsReloaded, KnownParameterCount = KnownParameterCount };
}

/// <summary>Marginal sample statistics, a central interval and diagnostics for one element.</summary>
public sealed record ElementSummary(string Name, double Mean, double StandardDeviation, double Lower,
    double Upper, double EffectiveSampleSize, double RHat)
{
    /// <summary>Gets the larger available ranked or folded split R-hat for unweighted chains.</summary>
    public double RankNormalizedRHat { get; init; } = double.NaN;

    /// <summary>Gets the effective sample size of the rank-normalized draws.</summary>
    public double BulkEffectiveSampleSize { get; init; } = double.NaN;

    /// <summary>Gets the smaller effective sample size of the two tail indicators.</summary>
    public double TailEffectiveSampleSize { get; init; } = double.NaN;

    /// <summary>Gets the estimated Monte Carlo standard error of the mean.</summary>
    public double MonteCarloStandardError => StandardDeviation / Math.Sqrt(EffectiveSampleSize);
}

/// <summary>A joint draw across all retained variables in a draw set.</summary>
public readonly record struct PosteriorDraw
{
    private readonly DrawSet _posterior;

    internal PosteriorDraw(DrawSet posterior, int chain, int draw) =>
        (_posterior, Chain, Draw) = (posterior, chain, draw);

    /// <summary>Gets the zero-based chain index.</summary>
    public int Chain { get; }
    /// <summary>Gets the zero-based draw index within the chain.</summary>
    public int Draw { get; }
    /// <summary>Gets the selected scalar or vector element at this draw.</summary>
    public double this[string name, int element] => _posterior[name].ChainValues(Chain)[Draw, element];
    /// <summary>Gets a scalar value. For a vector supply an explicit element index.</summary>
    public double this[string name] => _posterior[name].Length == 1 ? this[name, 0]
        : throw new ArgumentException("Supply an element index for a vector variable.", nameof(name));
}
