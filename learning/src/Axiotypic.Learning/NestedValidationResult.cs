// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Learning;

/// <summary>Estimates how well a procedure for choosing a plan predicts new rows.</summary>
/// <remarks>Each outer fold makes its own choice. No fitted models or inner predictions are kept.</remarks>
public sealed class NestedValidationResult : IContentSource
{
    internal NestedValidationResult(CrossValidationResult outer, FoldSelection[] selections, double[]? decisions = null)
    {
        Outer = outer;
        Selections = Array.AsReadOnly(selections);
        Decisions = decisions is null ? [] : Array.AsReadOnly(decisions);
    }

    /// <summary>Gets each outer decision in the original labels, or an empty list unless a threshold was tuned.</summary>
    /// <remarks>Rows used only for training have NaN. Each other row uses its own outer fold's rule.</remarks>
    public IReadOnlyList<double> Decisions { get; }

    /// <summary>Gets the predictions and scores on rows excluded from both the search and the refit.</summary>
    /// <remarks>Assignments and predictions follow the input order. The seed replays the whole evaluation.</remarks>
    public CrossValidationResult Outer { get; }

    /// <summary>Gets the choices and inner scores in outer fold order.</summary>
    public IReadOnlyList<FoldSelection> Selections { get; }

    /// <summary>Describes the outer scores as <see cref="CrossValidationResult.ToContent"/> does, with the choice of each fold.</summary>
    /// <remarks>
    /// One more column gives the zero-based index of the plan that each fold chose. If the search tuned a threshold, another
    /// gives that. The table leaves out the inner scores, which helped to choose the plans.
    /// </remarks>
    /// <param name="options">The culture, the number of digits and the most folds to show. The mean and the pooled score
    /// always show.</param>
    public RichContent ToContent(ContentOptions options) => ValidationContent.Describe(Outer, Selections, options);

    /// <summary>Writes the table from <see cref="ToContent"/> as text, in the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
