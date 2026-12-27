// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

/// <summary>Estimates how well a procedure for choosing a plan predicts new rows.</summary>
/// <remarks>Each outer fold makes its own choice. No fitted models or inner predictions are kept.</remarks>
public sealed class NestedValidationResult
{
    internal NestedValidationResult(CrossValidationResult outer, FoldSelection[] selections)
    {
        Outer = outer;
        Selections = Array.AsReadOnly(selections);
    }

    /// <summary>Gets the predictions and scores on rows excluded from both the search and the refit.</summary>
    /// <remarks>Assignments and predictions follow the input order. The seed replays the whole evaluation.</remarks>
    public CrossValidationResult Outer { get; }

    /// <summary>Gets the choices and inner scores in outer fold order.</summary>
    public IReadOnlyList<FoldSelection> Selections { get; }
}
