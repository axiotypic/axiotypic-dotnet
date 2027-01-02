// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

/// <summary>The best of several plans, fitted to all rows, and the scores of every plan.</summary>
/// <remarks>Choosing the plan with the best validation score can favor a plan that happened to do well on these folds.
/// Estimate performance on separate test rows or use <c>Validation.EvaluateSelection</c> to test the whole selection
/// procedure.</remarks>
/// <typeparam name="TModel">The type of model fitted by the plans, including any fitted transforms.</typeparam>
public sealed class PlanSelection<TModel> : IContentSource
{
    private readonly ComparedScore _compared;
    private readonly string? _primaryName;
    private readonly LabelRule? _labels;

    internal PlanSelection(TModel model, int bestIndex, CrossValidationResult best, PlanScores[] scores,
        ComparedScore compared, string? primaryName)
    {
        // An unnamed delegate and a threshold search do not retain a list of named measures.
        _compared = compared;
        _primaryName = primaryName;
        _labels = best.Labels;
        Model = model;
        BestIndex = bestIndex;
        Seed = best.Seed;
        FoldAssignments = best.FoldAssignments;
        Predictions = best.Predictions;
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(scores);
        FoldModels = best is CrossValidationResult<TModel> kept ? kept.FoldModels : [];
    }

    /// <summary>Gets the winner's fold models, in fold order, or an empty list if not requested.</summary>
    public IReadOnlyList<TModel> FoldModels { get; }

    /// <summary>Gets the best plan's model, fitted to all rows.</summary>
    public TModel Model { get; }

    /// <summary>Gets the zero-based position of the best plan in the list.</summary>
    public int BestIndex { get; }

    /// <summary>Gets the label that the probabilities are about, or null unless the plan is a classifier for two
    /// labels.</summary>
    /// <remarks>Every plan has the same two labels, but each can have its own threshold. Scores count this label as 1
    /// and the other as 0.</remarks>
    public double? PositiveLabel => _labels?.PositiveLabel;

    /// <summary>Gets the other label, or null unless the plan is a classifier for two labels.</summary>
    public double? NegativeLabel => _labels?.NegativeLabel;

    /// <summary>Gets the run seed, including when generated automatically.</summary>
    /// <remarks><c>CrossValidate</c> gives any of the plans the same folds and scores with this seed.</remarks>
    public ulong Seed { get; }

    /// <summary>
    /// Gets the zero-based index of the fold that held out each source row, or -1 for a row that was only trained on.
    /// Every plan had the same folds.
    /// </summary>
    public IReadOnlyList<int> FoldAssignments { get; }

    /// <summary>
    /// Gets the best plan's held-out prediction for each observation, in source order, or NaN for a row that was only
    /// trained on.
    /// </summary>
    /// <remarks>They come from the models fitted on each fold and not from <see cref="Model"/>. For a classifier, each
    /// one is the probability of <see cref="PositiveLabel"/>. The predictions of the other plans are not kept.</remarks>
    public IReadOnlyList<double> Predictions { get; }

    /// <summary>Gets the scores of every plan, in the order of the list.</summary>
    public IReadOnlyList<PlanScores> Scores { get; }

    /// <summary>Shows pooled scores by zero-based plan index, marking the winner even when rows are limited.</summary>
    public RichContent ToContent(ContentOptions options) =>
        SelectionContent.Plans(options, BestIndex, Scores, _compared, _primaryName, _labels);

    /// <summary>Writes the scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
