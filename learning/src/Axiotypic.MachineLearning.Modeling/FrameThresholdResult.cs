// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Estimates how well a choice of frame classifier and threshold works on new rows.</summary>
/// <remarks>
/// Each outer fold makes its own choice from its training rows. Count the false alarms and misses by passing
/// <see cref="Decisions"/> to <c>Metrics.DecisionsFromLabels</c>. If some rows were used only for training,
/// leave them out first. The inner scores keep one point per distinct held-out probability, so memory grows
/// with the rows, plans and outer folds.
/// </remarks>
public sealed class FrameThresholdResult : IContentSource
{
    private readonly NestedValidationResult _nested;

    internal FrameThresholdResult(NestedValidationResult nested)
    {
        _nested = nested;
        ProbabilityModels = ((CrossValidationResult<FittedFrameLogistic>)nested.Outer).FoldModels;
    }

    /// <summary>Gets the probabilities and scores on rows excluded from both the search and the refit.</summary>
    /// <remarks>Probabilities and fold assignments follow the source rows. Rows used only for training have
    /// probability NaN and assignment −1. The seed replays the whole evaluation.</remarks>
    public CrossValidationResult Outer => _nested.Outer;

    /// <summary>Gets each outer decision in the original labels and source order.</summary>
    /// <remarks>Each row uses the rule chosen by its own outer fold. Rows used only for training have NaN.</remarks>
    public IReadOnlyList<double> Decisions => _nested.Decisions;

    /// <summary>Gets the winning plan, chosen rule and inner scores for each outer fold.</summary>
    public IReadOnlyList<FoldSelection> Selections => _nested.Selections;

    /// <summary>Gets each fold's winning plan, fitted to that fold's outer training rows.</summary>
    /// <remarks>Inspect the learned feature rules and coefficients here. The label methods of these models still
    /// use the original plan's rule. The chosen rule is in <see cref="FoldSelection.LabelRule"/>.</remarks>
    public IReadOnlyList<FittedFrameLogistic> ProbabilityModels { get; }

    /// <summary>Shows the selected plan and held-out scores by outer fold, then the mean and pooled scores.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the folds shown. Both summaries cover every fold.</remarks>
    public RichContent ToContent(ContentOptions options) => _nested.ToContent(options);

    /// <summary>Writes the choices and scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
