// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Causal.Regression;

/// <summary>
/// The result of <see cref="LogisticFitEstimation.FitLogistic"/>: the checked comparison, the logistic fit or diagnostic and
/// any estimated probabilities and difference.
/// </summary>
public sealed class LogisticFitResult : IContentSource
{
    internal LogisticFitResult(OutcomeComparison comparison, FitResult<BinomialFit> fit,
        IReadOnlyList<EffectRow> summary, double? standardError)
    {
        Comparison = comparison;
        Fit = fit;
        Summary = summary;
        StandardError = standardError;
    }

    /// <summary>Gets the original comparison and its checked plan, even when fitting fails.</summary>
    public OutcomeComparison Comparison { get; }

    /// <summary>Gets the fitter's result, including its diagnostic on failure.</summary>
    public FitResult<BinomialFit> Fit { get; }

    /// <summary>
    /// Gets the control probability, treated probability and treated minus control difference, in that order.
    /// Only the difference has a 95% confidence interval. The list is empty if fitting failed.
    /// </summary>
    public IReadOnlyList<EffectRow> Summary { get; }

    /// <summary>Gets the delta method standard error of the probability difference, or null if fitting failed.</summary>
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
