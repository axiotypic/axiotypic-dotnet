// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>Checks a bound regression specification against a causal graph without fitting it.</summary>
public static class RegressionChecks
{
    /// <summary>
    /// Declares the exact set expected alongside the treatment. Copies the set, ignoring repeated members.
    /// The outcome check still tests the actual predictors.
    /// </summary>
    /// <exception cref="ArgumentNullException">The question, set or a member is null.</exception>
    /// <exception cref="ArgumentException">A member is foreign or an endpoint.</exception>
    public static DeclaredAdjustment AdjustFor(this TotalEffectQuestion question,
        params IEnumerable<DagVariable> adjustment)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(adjustment);
        var requested = new HashSet<DagVariable>();
        foreach (var variable in adjustment)
        {
            ArgumentNullException.ThrowIfNull(variable, nameof(adjustment));
            if (variable == question.Treatment || variable == question.Outcome)
            {
                throw new ArgumentException("The declared set must exclude the endpoints.", nameof(adjustment));
            }

            requested.Add(variable);
        }

        IReadOnlyList<DagVariable> ordered = [.. question.Graph.Variables.Where(requested.Contains)];
        if (ordered.Count != requested.Count)
        {
            throw new ArgumentException("Use variables from the question's graph.", nameof(adjustment));
        }

        return new(question, ordered);
    }

    /// <summary>Checks the treatment and all other predictor sources for adjustment of the total effect.</summary>
    /// <remarks>
    /// For a passing Gaussian model with an intercept and one linear term for each input, the report can add
    /// <see cref="ModelCode.PrecisionCost"/> and <see cref="ModelCode.PrecisionGain"/>. They concern least squares in a
    /// linear model with independent errors. The rules can miss a case, so no advisory does not mean that no other set is
    /// more precise.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The question or specification is null.</exception>
    /// <exception cref="ArgumentException">The map is ambiguous or names a foreign variable.</exception>
    public static ModelCheck CheckOutcome(this TotalEffectQuestion question, RegressionSpec specification,
        VariableMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(question);
        return Outcome(question, specification, map, null);
    }

    /// <summary>
    /// Checks direct inputs to the response. Review mode allows omissions with an advisory.
    /// Unexpected inputs fail in both modes.
    /// </summary>
    /// <exception cref="ArgumentNullException">The graph, response or specification is null.</exception>
    /// <exception cref="ArgumentException">The response is foreign or the map is ambiguous or foreign.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The mode is unknown.</exception>
    public static ModelCheck CheckMechanism(this Dag graph, DagVariable response, RegressionSpec specification,
        VariableMap? map = null, MechanismMode mode = MechanismMode.Exact)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(specification);
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        if (!graph.Variables.Contains(response))
        {
            throw new ArgumentException("Use a response from this graph.", nameof(response));
        }

        var binding = new SpecificationInputs(graph, response, specification, map);
        var parents = graph.Parents(response);
        var expected = parents.ToHashSet();
        foreach (var input in binding.Inputs)
        {
            if (!input.IsLatent && !expected.Contains(input))
            {
                binding.Add(new(ModelCode.UnexpectedInput, "Remove this input or revise the direct causes.", [input],
                    sourceName: binding.NameOf(input)));
            }
        }

        var actual = binding.Inputs.ToHashSet();
        foreach (var parent in parents)
        {
            if (!actual.Contains(parent))
            {
                binding.Add(new(ModelCode.OmittedParent, "Include this parent or justify omitting its effect.", [parent],
                    mode == MechanismMode.Review ? ModelSeverity.Advisory : ModelSeverity.Failure));
            }
        }

        return binding.Report(mode: mode);
    }

    internal static ModelCheck Outcome(TotalEffectQuestion question, RegressionSpec specification, VariableMap? map,
        IReadOnlyList<DagVariable>? declared)
    {
        ArgumentNullException.ThrowIfNull(specification);
        if (!question.IsSupported)
        {
            // Invalid calls still throw, even though the graph prevents checking any predictors.
            if (map is not null)
            {
                VariableMap.Resolve(question.Graph, map);
            }

            return new(question.Graph, question.Outcome, specification, question, null, declared, [], [],
                [.. question.Report.Diagnostics.Select(FromGraph)], null);
        }

        var binding = new SpecificationInputs(question.Graph, question.Outcome, specification, map);
        binding.CheckMissing();
        var treatment = question.Treatment;
        var actual = binding.Predictors.Where(v => v != treatment && v != question.Outcome).ToArray();
        if (declared is not null)
        {
            binding.CheckDeclaredInputs(declared);
            var difference = declared.ToHashSet();
            difference.SymmetricExceptWith(actual);
            if (difference.Count > 0)
            {
                binding.Add(new(ModelCode.SetMismatch, "Reconcile the declared set with the predictor sources.",
                    [.. question.Graph.Variables.Where(difference.Contains)]));
            }
        }

        AdjustmentFormula? formula = null;
        if (!binding.Predictors.Contains(treatment))
        {
            binding.Add(new(ModelCode.TreatmentAbsent, "Include the treatment as a predictor to vary it.", [treatment]));
            foreach (var item in question.Report.Diagnostics)
            {
                binding.Add(FromGraph(item));
            }
        }
        else
        {
            var check = question.CheckAdjustment(actual);
            foreach (var item in check.Report.Diagnostics)
            {
                // The mapping already reports a latent input with the source name.
                if (item.Code != AdjustmentCode.LatentInput)
                {
                    binding.Add(FromGraph(item));
                }
            }

            formula = check.Formula;
            binding.CheckCoefficients(treatment);
        }

        if (formula is null)
        {
            // A zero limit tests existence without enumerating any separators. The question's own
            // advisories were already included by the adjustment check or the missing-treatment case.
            var availability = question.FindMinimalAdjustmentSets(0);
            if (!availability.HasAdjustmentSet)
            {
                binding.Add(FromGraph(availability.Report.Diagnostics.Single(d => d.Code == AdjustmentCode.NoAdjustmentSet)));
            }
        }
        else
        {
            binding.CheckPrecision(formula);
        }

        return binding.Report(question: question, declared: declared, formula: formula);
    }

    private static ModelDiagnostic FromGraph(AdjustmentDiagnostic diagnostic)
    {
        var code = diagnostic.Code switch
        {
            AdjustmentCode.LatentEndpoint => ModelCode.LatentEndpoint,
            AdjustmentCode.NoAdjustmentSet => ModelCode.NoAdjustmentSet,
            AdjustmentCode.OpenBackDoor => ModelCode.OpenBackDoor,
            AdjustmentCode.OpenedCollider => ModelCode.OpenedCollider,
            AdjustmentCode.BlockedCausalPath => ModelCode.BlockedCausalPath,
            AdjustmentCode.OutcomeDescendant => ModelCode.OutcomeDescendant,
            AdjustmentCode.MediatorDescendant => ModelCode.MediatorDescendant,
            AdjustmentCode.NoCausalPath => ModelCode.NoCausalPath,
            AdjustmentCode.TreatmentDescendant => ModelCode.TreatmentDescendant,
            _ => throw new InvalidOperationException("Unknown adjustment diagnostic.")
        };
        return new(code, diagnostic.Message, diagnostic.Variables,
            diagnostic.IsAdvisory ? ModelSeverity.Advisory : ModelSeverity.Failure, adjustment: diagnostic);
    }
}
