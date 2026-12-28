// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>
/// A checked adjustment formula. At each treatment value, average the conditional outcome distribution given
/// the treatment and these variables over their joint population distribution. An empty set needs no averaging.
/// </summary>
/// <remarks>The graph check does not establish data support or fit a model.</remarks>
public sealed class AdjustmentFormula
{
    internal AdjustmentFormula(TotalEffectQuestion question, IReadOnlyList<DagVariable> variables)
    {
        Question = question;
        Variables = variables;
    }

    /// <summary>Gets the graph and endpoints for which the formula holds.</summary>
    public TotalEffectQuestion Question { get; }

    /// <summary>Gets the read-only adjustment set in declaration order.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }
}
