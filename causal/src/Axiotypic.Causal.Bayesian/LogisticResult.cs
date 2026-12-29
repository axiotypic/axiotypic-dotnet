// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;

namespace Axiotypic.Causal.Bayesian;

/// <summary>The comparison, observation check and any posterior draws and estimates.</summary>
public sealed class LogisticResult : IContentSource
{
    internal LogisticResult(OutcomeComparison comparison, ModelCheck report)
    {
        Comparison = comparison;
        Report = report;
        Summary = [];
    }

    internal LogisticResult(OutcomeComparison comparison, Posterior posterior, IReadOnlyList<EffectRow> summary)
    {
        Comparison = comparison;
        Report = comparison.Plan.Report;
        Posterior = posterior;
        Summary = summary;
    }

    /// <summary>Gets the original comparison with its graph check and training specification.</summary>
    public OutcomeComparison Comparison { get; }

    /// <summary>Gets the check of the observation. A pass says nothing about sampler convergence.</summary>
    public ModelCheck Report { get; }

    /// <summary>Gets the joint draws of beta, control, treated and difference, or null for an unverified observation.</summary>
    public Posterior? Posterior { get; }

    /// <summary>Gets the original sampler diagnostics, or null if sampling did not run.</summary>
    public SamplerDiagnostics? SamplerDiagnostics => Posterior?.Sampler;

    /// <summary>
    /// Gets the posterior means of the control probability, treated probability and paired difference, in that order.
    /// Only the difference carries a central 95% credible interval. The list is empty for an unverified observation.
    /// </summary>
    public IReadOnlyList<EffectRow> Summary { get; }

    /// <summary>
    /// Shows the posterior means and the credible interval for the difference, or the observation check if sampling
    /// did not run. It does not run the sampling checks.
    /// </summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Posterior is null ? options.GetContent(Report) : RichContent.Create(
            EffectTable.Create(options, Summary),
            new CalloutBlock(CalloutKind.Note,
                "The model check says nothing about sampler convergence. Run Posterior.CheckSampling() before using the estimates."));
    }

    /// <summary>Writes the estimates or the observation check as plain text in the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
