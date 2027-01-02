// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Causal;

/// <summary>The result of checking or seeking one adjustment set for a total effect.</summary>
public sealed class AdjustmentCheck
{
    internal AdjustmentCheck(TotalEffectQuestion question, IReadOnlyList<DagVariable>? variables,
        AdjustmentReport report)
    {
        Question = question;
        Variables = variables ?? [];
        Report = report;
        if (variables is not null && report.Passed)
        {
            Formula = new(question, variables);
        }
    }

    /// <summary>Gets the graph and endpoints of the question.</summary>
    public TotalEffectQuestion Question { get; }

    /// <summary>Gets the identification rule used for this check.</summary>
    public string Rule { get; } = "Adjustment criterion";

    /// <summary>Gets the read-only candidate set in declaration order, including rejected inputs.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>Gets the reasons for the decision.</summary>
    public AdjustmentReport Report { get; }

    /// <summary>Gets whether a set was available and passed the check, so that <see cref="Formula"/> is not null.</summary>
    /// <remarks>
    /// Without a formula, a failing <see cref="Report"/> explains why. A passing one then means that there was no set to check:
    /// <see cref="TotalEffectQuestion.FindOptimalAdjustmentSet"/> has none to offer without a causal path. An empty set that
    /// passed has a formula.
    /// </remarks>
    [MemberNotNullWhen(true, nameof(Formula))]
    public bool HasFormula => Formula is not null;

    /// <summary>Gets the formula when a candidate was available and passed the check, otherwise null.</summary>
    public AdjustmentFormula? Formula { get; }
}
