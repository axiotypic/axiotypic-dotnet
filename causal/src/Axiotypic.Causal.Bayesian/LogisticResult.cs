// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;

namespace Axiotypic.Causal.Bayesian;

/// <summary>The comparison, its check, the posterior draws and the estimates.</summary>
public sealed class LogisticResult : IContentSource
{
    internal LogisticResult(OutcomeComparison comparison, Posterior posterior, IReadOnlyList<EffectRow> summary)
    {
        Comparison = comparison;
        Posterior = posterior;
        Summary = summary;
    }

    /// <summary>Gets the original comparison with its graph check and training specification.</summary>
    public OutcomeComparison Comparison { get; }

    /// <summary>Gets the check of the fitted specification, which passed. It says nothing about sampler convergence.</summary>
    public ModelCheck Report => Comparison.Plan.Report;

    /// <summary>Gets the joint draws of beta, control, treated and difference.</summary>
    public Posterior Posterior { get; }

    // Model.Sample always records its run. Only draws from elsewhere have no record.
    /// <summary>Gets the original sampler diagnostics.</summary>
    public SamplerDiagnostics SamplerDiagnostics => Posterior.Sampler!;

    /// <summary>
    /// Gets the posterior means of the control probability, treated probability and paired difference, in that order.
    /// Only the difference carries a central 95% credible interval.
    /// </summary>
    public IReadOnlyList<EffectRow> Summary { get; }

    /// <summary>
    /// Shows the posterior means and the credible interval for the difference. It does not run the sampling checks.
    /// </summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return RichContent.Create(
            EffectTable.Create(options, Summary),
            new CalloutBlock(CalloutKind.Note,
                "The model check says nothing about sampler convergence. Run Posterior.CheckSampling() before using the estimates."));
    }

    /// <summary>Writes the estimates as plain text in the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
