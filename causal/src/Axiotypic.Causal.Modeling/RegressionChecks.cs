// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>Checks bound regression specifications without fitting a model or reading a new frame.</summary>
public static class RegressionChecks
{
    /// <summary>Checks the treatment and all other predictors as an adjustment set for the total effect.</summary>
    /// <exception cref="ArgumentException">A mapping is ambiguous or uses a foreign variable.</exception>
    public static ModelCheck CheckOutcome(this TotalEffectQuestion question, RegressionSpec specification, VariableMap? names = null)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(specification);
        return new SpecificationReader(question.Graph, specification, names).Outcome(question, null);
    }

    /// <summary>Requires exactly these adjustment variables in addition to the treatment. Copies the set in declaration order.</summary>
    /// <exception cref="ArgumentException">A member is an endpoint or does not belong to the graph.</exception>
    public static AdjustedEffect AdjustFor(this TotalEffectQuestion question, params IEnumerable<Variable> variables)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(variables);
        HashSet<Variable> requested = [];
        foreach (var variable in variables)
        {
            ArgumentNullException.ThrowIfNull(variable, nameof(variables));
            question.Graph.Parents(variable);
            if (variable == question.Treatment || variable == question.Outcome)
            {
                throw new ArgumentException("Exclude both endpoints from the adjustment set.", nameof(variables));
            }

            requested.Add(variable);
        }

        return new(question, [.. question.Graph.Variables.Where(requested.Contains)]);
    }

    /// <summary>Compares the predictors with the parents of the intended response. Review mode permits omitted parents only.</summary>
    /// <exception cref="ArgumentException">A mapping is ambiguous or a variable is foreign.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The mode is undefined.</exception>
    public static ModelCheck CheckMechanism(this Dag graph, Variable response, RegressionSpec specification,
        MechanismMode mode = MechanismMode.Exact, VariableMap? names = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(specification);
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        var parents = graph.Parents(response);
        return new SpecificationReader(graph, specification, names).Mechanism(response, parents, mode);
    }
}
