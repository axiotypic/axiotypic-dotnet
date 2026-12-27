// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Causal.Modeling;

// A reader belongs to one check. Preserve term-level evidence separately from the set used for graph queries.
internal sealed class SpecificationReader
{
    private readonly Dag _graph;
    private readonly RegressionSpec _spec;
    private readonly Dictionary<string, Variable> _sources;
    private readonly List<ModelSource> _mapping = [];
    private readonly HashSet<Variable> _inputs = [];
    private readonly List<ModelDiagnostic> _findings = [];

    internal SpecificationReader(Dag graph, RegressionSpec spec, VariableMap? names)
    {
        _graph = graph;
        _spec = spec;
        _sources = (names ?? VariableMap.Create()).Resolve(graph);
        var name = spec.Response.Name;
        var response = _sources.GetValueOrDefault(name);
        if (IsDefault(name) && (response is null || names?.IsExplicit(response) != true))
        {
            response = null;
        }

        _mapping.Add(new(name, SourceRole.Response, response, null, null, null));
        ReadTerms(spec.Design, null);
        foreach (var block in spec.Varying)
        {
            Add(block.Groups.Name, SourceRole.Group, block: block);
            ReadTerms(block.Design, block);
        }

        if (spec.Offset is { } offset)
        {
            Add(offset.Name, SourceRole.Offset);
        }

        if (spec.Response is BinomialResponse { TrialsName: { } trials })
        {
            Add(trials, SourceRole.Trials);
        }
    }

    internal ModelCheck Outcome(TotalEffectQuestion question, IReadOnlyList<Variable>? requested)
    {
        var treatment = question.Treatment;
        var outcome = question.Outcome;
        if (!question.IsSupported)
        {
            // A matching column cannot turn a latent endpoint into an observed one.
            Include(question.Report);
            return Finish(outcome, question, null, requested);
        }

        CheckSources(outcome);
        if (requested is not null)
        {
            foreach (var variable in requested)
            {
                if (variable.IsLatent && !_inputs.Contains(variable))
                {
                    _findings.Add(new(ModelCode.LatentInput, [variable], "Request an observed adjustment variable."));
                }
            }

            var differences = requested.ToHashSet();
            differences.SymmetricExceptWith(_inputs.Where(v => v != treatment && v != outcome));
            if (differences.Count > 0)
            {
                _findings.Add(new(ModelCode.SetMismatch, [.. _graph.Variables.Where(differences.Contains)],
                    "Compare the requested adjustment variables with the actual predictors. Add missing inputs or remove extras."));
            }
        }

        if (!_inputs.Contains(treatment))
        {
            Include(question.Report);
            _findings.Add(new(ModelCode.TreatmentAbsent, [treatment], "Include the treatment as a predictor to vary it."));
            foreach (var input in _graph.Variables.Where(v => v.IsLatent && _inputs.Contains(v)))
            {
                _findings.Add(new(ModelCode.LatentInput, [input], "Replace the latent input with an observed source."));
            }

            return Finish(outcome, question, null, requested);
        }

        // Even an exact match to a declaration needs the graph check. Extra predictors can open a collider.
        var check = question.CheckAdjustment(_inputs.Where(v => v != treatment && v != outcome));
        Include(check.Report);
        if (!check.Report.Passed && !question.HasAdjustmentSet())
        {
            _findings.Add(new(ModelCode.NoAdjustmentSet, [treatment, outcome],
                "No observed set identifies this effect by adjustment. Consider another identification rule."));
        }

        CoefficientAdvice.Add(_spec, treatment, _sources, _findings);
        return Finish(outcome, question, null, requested, check.Formula);
    }

    internal ModelCheck Mechanism(Variable response, IReadOnlyList<Variable> parents, MechanismMode mode)
    {
        CheckSources(response);
        var expected = parents.ToHashSet();
        foreach (var variable in _graph.Variables)
        {
            if (_inputs.Contains(variable))
            {
                if (variable.IsLatent)
                {
                    _findings.Add(new(ModelCode.LatentInput, [variable], "Replace the latent input with an observed source."));
                }
                else if (!expected.Contains(variable))
                {
                    _findings.Add(new(ModelCode.UnexpectedInput, [variable],
                        "Remove this input or justify an arrow from it to the response."));
                }
            }
            else if (expected.Contains(variable))
            {
                _findings.Add(new(ModelCode.OmittedParent, [variable],
                    "Omitting this parent restricts the response equation. Include it or justify the restriction.",
                    mode == MechanismMode.Review ? ModelSeverity.Advisory : ModelSeverity.Failure));
            }
        }

        return Finish(response, null, mode, null);
    }

    private void ReadTerms(DesignMatrix design, VaryingBlock? block)
    {
        foreach (var term in design.Schema.Terms)
        {
            foreach (var input in term.Inputs)
            {
                var variable = Add(input.Name, block is null ? SourceRole.Predictor : SourceRole.Varying, term, input, block);
                if (variable is not null)
                {
                    _inputs.Add(variable);
                }
            }
        }
    }

    private Variable? Add(string name, SourceRole role, Term? term = null, DesignInput? input = null, VaryingBlock? block = null)
    {
        var variable = _sources.GetValueOrDefault(name);
        _mapping.Add(new(name, role, variable, term, input, block));
        return variable;
    }

    private static bool IsDefault(string name) => name is "response" or "successes";

    private void CheckSources(Variable outcome)
    {
        var response = _mapping[0];
        if (response.Variable is null && IsDefault(response.Name))
        {
            _findings.Add(new(ModelCode.UnnamedResponse, [outcome],
                "Map the intended response explicitly. The bound name could be a default.",
                ModelSeverity.Unverified, response.Name));
        }
        else if (response.Variable != outcome || outcome.IsLatent)
        {
            _findings.Add(new(ModelCode.ResponseMismatch, [outcome],
                "Use a response that maps to the intended observed variable.", source: response.Name));
        }

        HashSet<string> unknown = new(StringComparer.Ordinal);
        foreach (var source in _mapping)
        {
            if (source.Input is not null && source.Variable is null && unknown.Add(source.Name))
            {
                _findings.Add(new(ModelCode.UnknownInput, [], "Map the predictor to a graph variable or revise the graph.",
                    source: source.Name, term: source.Term));
            }
        }

        foreach (var missing in _spec.Missing)
        {
            var variable = missing.Input == response.Name ? response.Variable : _sources.GetValueOrDefault(missing.Input);
            _findings.Add(new(ModelCode.MissingValues, variable is null ? [] : [variable],
                "Resolve the missing observation before comparing populations.", source: missing.Input, row: missing.Row));
        }

        foreach (var block in _spec.Varying)
        {
            Unsupported(block.Groups.Name, "Specify a within-group or population target before using varying coefficients.");
        }

        if (_spec.Offset is { } offset)
        {
            Unsupported(offset.Name, "Specify how the offset changes under the comparison.");
        }

        if (_spec.Response is BinomialResponse counts)
        {
            for (int i = 0; i < counts.Trials.Length; i++)
            {
                if (!counts.MissingTrials[i] && counts.Trials[i] != 1)
                {
                    Unsupported(counts.TrialsName, "Specify the observation unit for grouped binomial counts.");
                    break;
                }
            }
        }
    }

    private void Unsupported(string? name, string message)
    {
        var variable = name is null ? null : _sources.GetValueOrDefault(name);
        _findings.Add(new(ModelCode.UnsupportedTerm, variable is null ? [] : [variable], message, ModelSeverity.Unverified, name));
    }

    private void Include(AdjustmentReport report)
    {
        foreach (var finding in report.Diagnostics)
        {
            _findings.Add(new(finding));
        }
    }

    private ModelCheck Finish(Variable outcome, TotalEffectQuestion? question, MechanismMode? mode,
        IReadOnlyList<Variable>? requested, AdjustmentFormula? formula = null) =>
        new(_spec, outcome, question, mode, [.. _mapping], [.. _graph.Variables.Where(_inputs.Contains)], requested,
            new ModelReport([.. _findings]), formula);
}
