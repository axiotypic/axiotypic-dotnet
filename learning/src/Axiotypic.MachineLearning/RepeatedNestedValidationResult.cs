// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

/// <summary>Outer predictions and the separate search that chose a plan for each outer split.</summary>
/// <remarks>Only outer refits can be retained. This evaluation does not fit a final model on all rows.</remarks>
public sealed class RepeatedNestedValidationResult<TModel> : IContentSource
{
    internal RepeatedNestedValidationResult(RepeatedValidationResult<TModel> outer, RepeatedFoldSelection[] selections)
    {
        Outer = outer;
        Selections = ImmutableCollectionsMarshal.AsImmutableArray(selections);
    }

    /// <summary>Gets scores and predictions on rows excluded from both the search and the refit.</summary>
    public RepeatedValidationResult<TModel> Outer { get; }

    /// <summary>Gets one choice per outer split, in repetition then split order.</summary>
    public IReadOnlyList<RepeatedFoldSelection> Selections { get; }

    /// <summary>Shows plan indices by outer split and scores by repetition, then means over all repetitions.</summary>
    public RichContent ToContent(ContentOptions options) =>
        SelectionContent.Repetitions(options, Outer.Repetitions, Selections, Outer.Labels);

    /// <summary>Writes the scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
