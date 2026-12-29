// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

/// <summary>Estimates how well a procedure for choosing a plan predicts new rows.</summary>
/// <remarks>Each outer fold makes its own choice. The result keeps no fitted models. After a search for a threshold,
/// the inner scores keep one point for each distinct held-out probability, so memory grows with the rows, plans and
/// outer folds.</remarks>
public sealed class NestedValidationResult : IContentSource
{
    internal NestedValidationResult(CrossValidationResult outer, FoldSelection[] selections, double[]? decisions = null)
    {
        Outer = outer;
        Selections = ImmutableCollectionsMarshal.AsImmutableArray(selections);
        Decisions = decisions is null ? [] : ImmutableCollectionsMarshal.AsImmutableArray(decisions);
    }

    /// <summary>Gets each outer decision in the original labels, or an empty list unless a threshold was tuned.</summary>
    /// <remarks>Rows used only for training have NaN. Each other row uses its own outer fold's rule.</remarks>
    public IReadOnlyList<double> Decisions { get; }

    /// <summary>Gets the predictions and scores on rows excluded from both the search and the refit.</summary>
    /// <remarks>Assignments and predictions follow the input order. The seed replays the whole evaluation.</remarks>
    public CrossValidationResult Outer { get; }

    /// <summary>Gets the choices and inner scores in outer fold order.</summary>
    public IReadOnlyList<FoldSelection> Selections { get; }

    /// <summary>Shows the selected plan and held-out scores by outer fold, then the mean and pooled scores.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the folds shown. Both summaries cover every fold.</remarks>
    public RichContent ToContent(ContentOptions options) => Outer.DescribeScores(options, Selections);

    /// <summary>Writes the choices and scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
