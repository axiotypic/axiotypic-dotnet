// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

/// <summary>The outer scores and inner choices from nested validation with named measures.</summary>
public sealed class NestedValidationResult<TModel>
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
}
