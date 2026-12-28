// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Learning;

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
