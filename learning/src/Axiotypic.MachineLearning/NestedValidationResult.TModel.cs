// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

/// <summary>The outer scores and inner choices from nested validation with named measures.</summary>
public sealed class NestedValidationResult<TModel> : IContentSource
{
    internal NestedValidationResult(NestedValidationResult result)
    {
        Outer = (CrossValidationResult<TModel>)result.Outer;
        Selections = result.Selections;
    }

    /// <summary>Gets the scores and predictions on rows left out of selection and any requested outer models.</summary>
    public CrossValidationResult<TModel> Outer { get; }

    /// <summary>Gets each search's choices and inner scores, in outer fold order.</summary>
    public IReadOnlyList<FoldSelection> Selections { get; }

    /// <summary>Shows the selected plan and held-out scores by outer fold, then the mean and pooled scores.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the folds shown. Both summaries cover every fold.</remarks>
    public RichContent ToContent(ContentOptions options) => Outer.DescribeScores(options, Selections);

    /// <summary>Writes the choices and scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
