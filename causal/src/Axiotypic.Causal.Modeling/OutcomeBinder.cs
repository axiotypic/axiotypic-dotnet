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
    /// <exception cref="ArgumentException">
    /// The mapping is invalid, or the formula cannot bind the columns of the frame. The second error names the frame.
    /// </exception>
    public static OutcomeBinding BindOutcome(this TotalEffectQuestion question, RegressionFormula formula,
        IReadOnlyDataFrame frame, VariableMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(question);
        return Bind(question, null, formula, frame, map);
    }

    /// <summary>
    /// Binds a comparison from a checked adjustment formula. The predictors must match its variables exactly, as for the
    /// same set in <see cref="RegressionChecks.AdjustFor"/>.
    /// </summary>
    /// <remarks>
    /// The formula establishes a graph criterion only. The binding still checks the actual predictors, treatment levels,
    /// missing values and data support.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The adjustment, formula or frame is null.</exception>
    /// <exception cref="ArgumentException">
    /// The mapping is invalid, or the formula cannot bind the columns of the frame. The second error names the frame.
    /// </exception>
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // No call can match both of these, because no value is a question and a checked formula.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    public static OutcomeBinding BindOutcome(this AdjustmentFormula adjustment, RegressionFormula formula,
        IReadOnlyDataFrame frame, VariableMap? map = null)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        return Bind(adjustment.Question, adjustment.Variables, formula, frame, map);
    }

    internal static OutcomeBinding Bind(TotalEffectQuestion question, IReadOnlyList<DagVariable>? declared,
        RegressionFormula formula, IReadOnlyDataFrame frame, VariableMap? map)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(frame);

        // Training, support checks and both interventions must read the same untransformed rows.
        var snapshot = frame.Snapshot();
        if (snapshot.RowCount == 0)
        {
            throw new ArgumentException("The frame has no rows.", nameof(frame));
        }

        RegressionSpec spec;
        try
        {
            spec = formula.Bind(snapshot);
        }
        catch (ArgumentException exception) when (exception.ParamName != nameof(frame))
        {
            // The columns are arguments of internal calls. The message says which one is at fault.
            string message = exception.Message.Replace($" (Parameter '{exception.ParamName}')", "", StringComparison.Ordinal);
            throw new ArgumentException($"The formula cannot bind the frame. {message}", nameof(frame), exception);
        }

        var report = RegressionChecks.Outcome(question, spec, map, declared);
        List<ModelDiagnostic> findings = [.. report.Diagnostics.Where(d =>
            d.Code is ModelCode.MissingValues or ModelCode.UnsupportedTerm)];

        if (!question.IsSupported)
        {
            // The graph report stops at the latent endpoint, but a missing row is still a fault in the data.
            findings.AddRange(SpecificationInputs.FindMissing(spec, VariableMap.Resolve(question.Graph, map)));
        }

        if (spec.Response is not (BinomialResponse or GaussianResponse))
        {
            findings.Add(new(ModelCode.UnsupportedTerm, "Use one Bernoulli or Gaussian outcome per row.", [question.Outcome],
                ModelSeverity.Unverified, spec.Response.Name));
        }

        var exposure = report.Mapping.FirstOrDefault(s => s.Role == SourceRole.Predictor && s.Variable == question.Treatment);
        var descendants = question.Graph.Descendants(question.Treatment).ToHashSet();
        foreach (var source in report.Mapping.Where(s => s.Role == SourceRole.Predictor && s != exposure))
        {
            IReadOnlyList<DagVariable> variables = source.Variable is { } variable ? [variable] : [];
            if (variables.Any(descendants.Contains))
            {
                findings.Add(new(ModelCode.PostTreatmentInput, "Use baseline inputs measured before treatment.",
                    variables, sourceName: source.Name));
            }

            // The strata use every input, even one outside the graph. If no input matches the treatment, one without
            // a variable could be the treatment under another name, so it might not be a baseline input.
            if ((source.Variable is not null || exposure is not null)
                && source.Terms.Any(term => term.Kind == TermKind.Continuous) && IsContinuous(source.Input!.ItemType))
            {
                findings.Add(new(ModelCode.UnsupportedTerm, "Use a categorical input or integer baseline codes.",
                    variables, ModelSeverity.Unverified, source.Name));
            }
        }

        OutcomePlan? plan = null;
        var support = BindingStatus.NotEvaluated;
        if (findings.Count == 0 && exposure is not null)
        {
            plan = InterventionRows.CreatePlan(report, snapshot, exposure, findings);
            support = findings.Any(d => d.Code is ModelCode.NonBinaryTreatment or ModelCode.EmptyStratum)
                ? BindingStatus.Failed : BindingStatus.Passed;
        }

        return new(report, new([.. findings], support), plan);
    }

    private static bool IsContinuous(Type type) =>
        type == typeof(double) || type == typeof(float) || type == typeof(Half) || type == typeof(decimal)
        || type == typeof(NaFloat<double>) || type == typeof(NaFloat<float>) || type == typeof(NaFloat<Half>);
}
