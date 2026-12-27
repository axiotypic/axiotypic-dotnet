// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>A pre-fit check of an existing, immutable regression specification against one causal graph.</summary>
public sealed class ModelCheck
{
    internal ModelCheck(RegressionSpec specification, Variable outcome, TotalEffectQuestion? question,
        MechanismMode? mode, IReadOnlyList<ModelSource> mapping, IReadOnlyList<Variable> inputs,
        IReadOnlyList<Variable>? requested, ModelReport report, AdjustmentFormula? formula)
    {
        Specification = specification;
        Outcome = outcome;
        Question = question;
        Mode = mode;
        Mapping = mapping;
        Inputs = inputs;
        RequestedAdjustment = requested;
        Report = report;
        Formula = report.Passed ? formula : null;
    }

    /// <summary>Gets the original specification, with its fitted schema, link, trial counts and missing rows.</summary>
    public RegressionSpec Specification { get; }

    /// <summary>Gets the intended response variable.</summary>
    public Variable Outcome { get; }

    /// <summary>Gets the total effect question, or null for a mechanism check.</summary>
    public TotalEffectQuestion? Question { get; }

    /// <summary>Gets the parent coverage mode, or null for an outcome check.</summary>
    public MechanismMode? Mode { get; }

    /// <summary>Gets the rule applied to the model's inputs.</summary>
    public string Rule => Question is null ? "Direct parents" : "Adjustment criterion";

    /// <summary>Gets every source use in specification order, including unresolved sources and auxiliary columns.</summary>
    public IReadOnlyList<ModelSource> Mapping { get; }

    /// <summary>Gets the distinct mapped predictors in graph declaration order, including local predictors.</summary>
    public IReadOnlyList<Variable> Inputs { get; }

    /// <summary>Gets the explicitly requested set, or null when no set was specified.</summary>
    public IReadOnlyList<Variable>? RequestedAdjustment { get; }

    /// <summary>Gets the decision and its reasons.</summary>
    public ModelReport Report { get; }

    /// <summary>Gets the checked formula only for a passing total effect check. The formula does not establish data support.</summary>
    public AdjustmentFormula? Formula { get; }
}
