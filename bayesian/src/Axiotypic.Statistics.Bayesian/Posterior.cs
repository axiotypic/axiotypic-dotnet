// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Draws from a fitted model, including parameters and named calculations on their declared scales.</summary>
/// <remarks>
/// Each draw represents one possible set of values given the observations. Values at the same chain and
/// draw index belong together. Use <see cref="DrawSet.Probability"/> for a comparison between variables
/// and <see cref="VariableDraws.Probability(Func{double, bool}, int)"/> for an event involving one element.
/// </remarks>
public sealed partial class Posterior : ParameterDraws
{
    private Posterior(SamplerDiagnostics sampler, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters,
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
        Responses = source.Responses;
        _logLikelihoods = Array.ConvertAll(logLikelihoods, item => item.For(this));
    }

    internal static Posterior From(NutsSample sample, CompiledModel model, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = sample.Options;
        var variables = new VariableDraws[model.Parameters.Count + model.Outputs.Count];
        var i = 0;
        foreach (var block in model.Parameters)
        {
            variables[i++] = new VariableDraws(options.Chains, options.Draws, block);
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
                    variables[j].Store(chain.Index, draw, position.Slice(block.Offset, block.Length), block.Transform, block.Bounds);
                }

                model.EvaluateOutputs(position, scratch, variables, chain.Index, draw, model.Parameters.Count);
            }
        }

        var sampler = new SamplerDiagnostics(options, [.. sample.Chains.Select(c => c.RetainedDiagnostics)],
            [.. sample.Chains.Select(c => c.Warmup)])
        {
            Record = sample.Record,
        };
        return new Posterior(sampler, variables, model.Parameters, model.DensityId)
        {
            KnownParameterCount = model.Parameters.Count,
            Responses = model.RecordResponses(),
        };
    }

    // Null after a reload. A file cannot show that a new model has the same priors and data.
    internal object? DensityId { get; }

    // Keep scores tied to the exact source without retaining the posterior and its draws.
    internal object FitId { get; } = new();

    /// <inheritdoc cref="SamplerDiagnostics.Options"/>
    public NutsOptions Options => Sampler!.Options;
    /// <summary>Gets the requested private record. Ordinary and reloaded posteriors have none.</summary>
    public SamplingRecord? Record => Sampler!.Record;
    /// <summary>Gets the diagnostics of retained transitions in one chain.</summary>
    public ReadOnlySpan<NutsDrawDiagnostics> Statistics(int chain) => Sampler!.Statistics(chain);
    /// <inheritdoc cref="SamplerDiagnostics.Warmup"/>
    public WarmupRecord? Warmup(int chain) => Sampler!.Warmup(chain);
    /// <summary>Gets the number of divergent retained transitions, excluding warm-up.</summary>
    /// <remarks>
    /// A divergence signals trouble following the path through parameter space. It can mean that draws miss
    /// an important region, even when different chains agree. Inspect <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/>
    /// before relying on estimates.
    /// </remarks>
    public int Divergences => Sampler!.Divergences;
    /// <summary>Gets the number of retained transitions stopped by the depth limit.</summary>
    public int MaximumDepthHits => Sampler!.MaximumDepthHits;
    /// <inheritdoc cref="SamplerDiagnostics.Ebfmi"/>
    public double Ebfmi(int chain) => Sampler!.Ebfmi(chain);

    /// <summary>Selects variables in the supplied order without changing the joint draw indices.</summary>
    /// <remarks>
    /// Call <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/> first. It cannot pass after this drops a
    /// parameter, because one that did not converge can make the draws of the others wrong. You can drop a calculation from
    /// <see cref="Model.Deterministic(string, Expr, Dimension?)"/> without this effect.
    /// </remarks>
    public Posterior Keep(params string[] names)
        => new(Sampler!, Select(names), Parameters, DensityId)
        {
            IsReloaded = IsReloaded,
            KnownParameterCount = KnownParameterCount,
            Responses = Responses,
        };
}
