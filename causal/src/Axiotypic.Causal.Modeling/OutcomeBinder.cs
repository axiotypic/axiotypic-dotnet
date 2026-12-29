// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>Binds a regression formula and checks a comparison over the training rows before any fit.</summary>
public static class OutcomeBinder
{
    /// <summary>
    /// Checks the actual predictors and snapshots the two interventions using the fitted training schema.
    /// Supply one Bernoulli or Gaussian observation per row, a binary treatment and discrete baseline inputs.
    /// </summary>
    /// <exception cref="ArgumentNullException">The question, formula or frame is null.</exception>
    /// <exception cref="ArgumentException">The mapping is invalid or the formula cannot bind the supplied columns.</exception>
    public static OutcomeBinding BindOutcome(this TotalEffectQuestion question, RegressionFormula formula,
        IReadOnlyDataFrame frame, VariableMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(question);
        return Bind(question, null, formula, frame, map);
    }

    internal static OutcomeBinding Bind(TotalEffectQuestion question, IReadOnlyList<DagVariable>? declared,
        RegressionFormula formula, IReadOnlyDataFrame frame, VariableMap? map)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(frame);
        if (!question.IsSupported && map is not null)
        {
            // The graph check returns the endpoint diagnostics before resolving names in this case.
            VariableMap.Resolve(question.Graph, map);
        }

        // Training, support checks and both interventions must read the same untransformed rows.
        var snapshot = frame.Snapshot();
        var spec = formula.Bind(snapshot);
        var report = RegressionChecks.Outcome(question, spec, map, declared);
        List<ModelDiagnostic> findings = [.. report.Diagnostics.Where(d =>
            d.Code is ModelCode.MissingValues or ModelCode.UnsupportedTerm)];

        if (spec.Response is not (BinomialResponse or GaussianResponse))
        {
            findings.Add(new(ModelCode.UnsupportedTerm, "Use one Bernoulli or Gaussian outcome per row.", [question.Outcome],
                ModelSeverity.Unverified, spec.Response.Name));
        }

        var descendants = question.Graph.Descendants(question.Treatment).ToHashSet();
        foreach (var source in report.Mapping)
        {
            if (source is not { Role: SourceRole.Predictor, Variable: { } variable } || variable == question.Treatment)
            {
                continue;
            }

            if (descendants.Contains(variable))
            {
                findings.Add(new(ModelCode.PostTreatmentInput, "Use baseline inputs measured before treatment.",
                    [variable], sourceName: source.Name));
            }

            if (source.Terms.Any(term => term.Kind == TermKind.Continuous) && IsContinuous(source.Input!.ItemType))
            {
                findings.Add(new(ModelCode.UnsupportedTerm, "Use a categorical input or integer baseline codes.",
                    [variable], ModelSeverity.Unverified, source.Name));
            }
        }

        OutcomePlan? plan = null;
        var exposure = report.Mapping.FirstOrDefault(s => s.Role == SourceRole.Predictor && s.Variable == question.Treatment);
        if (findings.Count == 0 && exposure is not null)
        {
            plan = InterventionRows.CreatePlan(report, snapshot, exposure.Name, findings);
        }

        return new(report, new([.. findings]), plan);
    }

    private static bool IsContinuous(Type type) =>
        type == typeof(double) || type == typeof(float) || type == typeof(Half) || type == typeof(decimal)
        || type == typeof(NaFloat<double>) || type == typeof(NaFloat<float>) || type == typeof(NaFloat<Half>);
}
