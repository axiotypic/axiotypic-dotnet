// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

/// <summary>The best of several plans for the same declared classes, fitted to all rows, and the scores of every
/// plan.</summary>
/// <remarks>The scores of the best plan helped to choose it, so they are a little too good. Estimate performance on rows
/// that were not part of the comparison.</remarks>
/// <typeparam name="TModel">The type of model fitted by the plans, including any fitted transforms.</typeparam>
public sealed class MulticlassPlanSelection<TModel> : IContentSource
{
    internal MulticlassPlanSelection(TModel model, int bestIndex, MulticlassValidationResult<TModel> best,
        PlanScores[] scores)
    {
        Model = model;
        BestIndex = bestIndex;
        Best = best;
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(scores);
    }

    /// <summary>Gets the best plan's model, fitted to all rows.</summary>
    public TModel Model { get; }

    /// <summary>Gets the zero-based position of the best plan in the list. The first of several equal plans
    /// wins.</summary>
    public int BestIndex { get; }

    /// <summary>Gets the validation of the best plan: its held-out probabilities and decisions, the folds and seed that
    /// every plan had, and any requested fold models.</summary>
    /// <remarks>Its probabilities come from the models fitted on each fold and not from <see cref="Model"/>. The
    /// probabilities of the other plans are not kept.</remarks>
    public MulticlassValidationResult<TModel> Best { get; }

    /// <summary>Gets the scores of every plan, in the order of the list.</summary>
    public IReadOnlyList<PlanScores> Scores { get; }

    /// <summary>Shows pooled scores by zero-based plan index, marking the winner even when rows are limited.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        var primary = Best.Metrics[0].Score;
        return SelectionContent.Plans(options, BestIndex, Scores, primary.Compared, primary.Name, labels: null);
    }

    /// <summary>Writes the scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
