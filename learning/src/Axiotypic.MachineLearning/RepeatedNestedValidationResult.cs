// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>Outer predictions and the separate search that chose a plan for each outer split.</summary>
/// <remarks>Only outer refits can be retained. This evaluation does not fit a final model on all rows.</remarks>
public sealed class RepeatedNestedValidationResult<TModel>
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
}
