// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>
/// The front-door formula for a total effect. For each joint value of the set, average the outcome distribution
/// over the population distribution of treatment. Then average over the set's distribution at the chosen treatment.
/// </summary>
/// <remarks>The graph check does not establish data support or fit either model.</remarks>
public sealed class FrontDoorFormula
{
    internal FrontDoorFormula(TotalEffectQuestion question, IReadOnlyList<DagVariable> variables)
    {
        Question = question;
        Variables = variables;
    }

    /// <summary>Gets the graph and endpoints for which the formula holds.</summary>
    public TotalEffectQuestion Question { get; }

    /// <summary>Gets the read-only front-door set in declaration order.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>
    /// Gets the discrete formula. Here t is the chosen treatment, t' ranges over treatment levels,
    /// m ranges over joint values of the set and y denotes an outcome value.
    /// </summary>
    public string Expression { get; } = "P(y | do(t)) = sum over m of P(m | t) * sum over t' of P(y | m, t') P(t')";

    /// <summary>Gets the support condition that the analyst must check separately.</summary>
    public string SupportRequirement { get; } =
        "Each treatment level must occur with each joint value of the front-door set that the formula uses.";
}
