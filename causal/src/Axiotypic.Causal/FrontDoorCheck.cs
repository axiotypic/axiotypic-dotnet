// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Causal;

/// <summary>The result of checking or seeking one front-door set for a total effect.</summary>
public sealed class FrontDoorCheck
{
    internal FrontDoorCheck(TotalEffectQuestion question, IReadOnlyList<DagVariable> variables,
        IReadOnlyList<FrontDoorDiagnostic> diagnostics)
    {
        Question = question;
        Variables = variables;
        Report = new(diagnostics);
        if (Report.Passed)
        {
            Formula = new(question, variables);
        }
    }

    /// <summary>Gets the graph and endpoints of the question.</summary>
    public TotalEffectQuestion Question { get; }

    /// <summary>Gets the identification rule used for this check.</summary>
    public string Rule { get; } = "Front-door criterion";

    /// <summary>Gets the read-only set in declaration order, including rejected inputs. A failed search has no members.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>Gets the reasons for the decision.</summary>
    public FrontDoorReport Report { get; }

    /// <summary>Gets whether the set passed the check, so that <see cref="Formula"/> is not null.</summary>
    [MemberNotNullWhen(true, nameof(Formula))]
    public bool HasFormula => Formula is not null;

    /// <summary>Gets the formula if the set passed, otherwise null.</summary>
    public FrontDoorFormula? Formula { get; }
}
