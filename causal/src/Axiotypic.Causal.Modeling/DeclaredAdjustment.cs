// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>A total effect question with an explicit set to compare with the actual predictors.</summary>
public sealed class DeclaredAdjustment
{
    internal DeclaredAdjustment(TotalEffectQuestion question, IReadOnlyList<DagVariable> variables)
    {
        Question = question;
        Variables = variables;
    }

    /// <summary>Gets the original question.</summary>
    public TotalEffectQuestion Question { get; }

    /// <summary>Gets the copied set in graph order.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>Checks the actual inputs and requires an exact match to the declared adjustment set.</summary>
    /// <exception cref="ArgumentNullException">The specification is null.</exception>
    /// <exception cref="ArgumentException">The map is ambiguous or names a foreign variable.</exception>
    public ModelCheck CheckOutcome(RegressionSpec specification, VariableMap? map = null) =>
        RegressionChecks.Outcome(Question, specification, map, Variables);

    /// <summary>Binds a comparison and requires the predictors to match this declared set exactly.</summary>
    /// <exception cref="ArgumentNullException">The formula or frame is null.</exception>
    /// <exception cref="ArgumentException">The mapping is invalid or the formula cannot bind the supplied columns.</exception>
    public OutcomeBinding BindOutcome(RegressionFormula formula, IReadOnlyDataFrame frame, VariableMap? map = null) =>
        OutcomeBinder.Bind(Question, Variables, formula, frame, map);
}
