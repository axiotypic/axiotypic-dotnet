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

    /// <summary>Gets the joint draws of beta, control, treated and difference. Every result has them.</summary>
    /// <remarks>
    /// Having draws does not mean that the sampler worked well. Neither does a <see cref="Report"/> that passed, which covers
    /// only the specification. Read <see cref="SamplingCheck.Passed"/> from
    /// <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/>.
    /// </remarks>
    public Posterior Posterior { get; }

    // Model.Sample always records its run. Only draws from elsewhere have no record.
    /// <summary>Gets the original sampler diagnostics.</summary>
    public SamplerDiagnostics SamplerDiagnostics => Posterior.Sampler!;

    /// <summary>
    /// Gets the posterior means of the control probability, treated probability and paired difference, in that order.
    /// Only the difference carries a central 95% credible interval.
    /// </summary>
    /// <remarks>
    /// The level is fixed. The limits are the 2.5th and 97.5th percentiles of the draws, estimated with
    /// <see cref="Axiotypic.Statistics.QuantileMethod.Linear"/>. For another level or kind of interval, summarize the
    /// <c>difference</c> variable of <see cref="Posterior"/>. That summary also records its level, kind and quantile
    /// method, and at 95% it has the same limits up to rounding.
    /// </remarks>
    /// <example>
    /// Get the same interval with a record of how it was chosen, then a shortest 90% interval.
    /// <code language="csharp">
    /// using Axiotypic.Causal.Bayesian;
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// internal static class Differences
    /// {
    ///     public static (ElementSummary Central, CredibleInterval Shortest) Summarize(LogisticResult result)
    ///     {
    ///         var difference = result.Posterior["difference"];
    ///         return (difference.Summary(level: 0.95), difference.ShortestInterval(level: 0.9));
    ///     }
    /// }
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Causal.Bayesian
    ///
    /// let summarize (result: LogisticResult) =
    ///     let difference = result.Posterior["difference"]
    ///     difference.Summary(level = 0.95), difference.ShortestInterval(level = 0.9)
    /// </code>
    /// </example>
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
