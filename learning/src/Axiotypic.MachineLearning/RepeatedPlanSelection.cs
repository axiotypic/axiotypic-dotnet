// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

/// <summary>The winner of a repeated comparison, refitted on all development rows.</summary>
/// <remarks>Use nested validation to estimate the performance of the search. The winning scores helped choose the plan.</remarks>
public sealed class RepeatedPlanSelection<TModel> : IContentSource
{
    internal RepeatedPlanSelection(TModel model, int bestIndex, RepeatedValidationResult<TModel> best,
        RepeatedPlanScores[] scores)
    {
        Model = model;
        BestIndex = bestIndex;
        Best = best;
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(scores);
    }

    /// <summary>Gets the model fitted to all rows with the original run seed.</summary>
    public TModel Model { get; }

    /// <summary>Gets the zero-based index of the winning plan. The first plan wins a tie.</summary>
    public int BestIndex { get; }

    /// <summary>Gets the winner's held-out predictions, shared splits and seeds, scores and any requested fold models.</summary>
    public RepeatedValidationResult<TModel> Best { get; }

    /// <summary>Gets the scores of every plan in candidate order.</summary>
    public IReadOnlyList<RepeatedPlanScores> Scores { get; }

    /// <summary>Shows mean pooled scores across repetitions, marking the winning plan even when rows are limited.</summary>
    public RichContent ToContent(ContentOptions options) =>
        SelectionContent.RepeatedPlans(options, BestIndex, Scores, Best.Labels);

    /// <summary>Writes the scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
