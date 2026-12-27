// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>A question with an explicit adjustment set to compare against the actual predictors.</summary>
public sealed class AdjustedEffect
{
    internal AdjustedEffect(TotalEffectQuestion question, IReadOnlyList<Variable> variables)
    {
        Question = question;
        Variables = variables;
    }

    /// <summary>Gets the original question.</summary>
    public TotalEffectQuestion Question { get; }

    /// <summary>Gets the requested adjustment set in declaration order.</summary>
    public IReadOnlyList<Variable> Variables { get; }

    /// <summary>Checks the actual set against the graph and reports differences from the requested set.</summary>
    /// <exception cref="ArgumentException">A mapping is ambiguous or uses a foreign variable.</exception>
    public ModelCheck CheckOutcome(RegressionSpec specification, VariableMap? names = null)
    {
        ArgumentNullException.ThrowIfNull(specification);
        return new SpecificationReader(Question.Graph, specification, names).Outcome(Question, Variables);
    }
}
