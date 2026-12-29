// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Causal.Regression;

/// <summary>The checked comparison, least-squares fit or diagnostic and estimated means in outcome units.</summary>
public sealed class GaussianResult : IContentSource
{
    internal GaussianResult(OutcomeComparison comparison, FitResult<GaussianFit> fit,
        IReadOnlyList<EffectRow> summary, double? standardError)
    {
        Comparison = comparison;
        Fit = fit;
        Summary = summary;
        StandardError = standardError;
    }

    /// <summary>Gets the original comparison and its graph check, even when fitting fails.</summary>
    public OutcomeComparison Comparison { get; }

    /// <summary>Gets the least-squares fit or its original failure diagnostic.</summary>
    public FitResult<GaussianFit> Fit { get; }

    /// <summary>
    /// Gets the control mean, treated mean and treated minus control difference. A failed fit gives no rows.
    /// With residual degrees of freedom the difference has a 95% confidence interval.
    /// </summary>
    public IReadOnlyList<EffectRow> Summary { get; }

    /// <summary>Gets the standard error of the difference, or null on failure or without residual degrees of freedom.</summary>
    public double? StandardError { get; }

    /// <summary>Shows both interventions and their difference, or the reason the model could not be fitted.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Summary.Count == 0 ? options.GetContent(Fit)
            : RichContent.Create(EffectTable.Create(options, Summary, StandardError));
    }

    /// <summary>Writes the estimates or the fitting diagnostic as plain text in the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
