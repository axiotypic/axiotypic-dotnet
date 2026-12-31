// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

// A bound specification has already checked row counts, fitted levels, shared types and transformations.
// Keep its input objects. Reconstructing names from labels would lose both identity and encoding.
internal sealed partial class SpecificationInputs
{
    private readonly Dag _graph;
    private readonly DagVariable _response;
    private readonly RegressionSpec _spec;
    private readonly Dictionary<string, DagVariable> _matches;
    private readonly Dictionary<DagVariable, string> _names = [];
    private readonly List<ModelSource> _sources = [];
    private readonly List<ModelDiagnostic> _diagnostics = [];

    public SpecificationInputs(Dag graph, DagVariable response, RegressionSpec spec, VariableMap? map)
    {
        _graph = graph;
        _response = response;
        _spec = spec;
        _matches = VariableMap.Resolve(graph, map);
        var name = spec.Response.Name;
        var ambiguous = (name is "response" or "successes") && map?.Contains(name) != true;
        var mapped = ambiguous ? null : _matches.GetValueOrDefault(name);
        _sources.Add(new(name, SourceRole.Response, mapped, map?.Contains(name) == true, null, [], null));
        if (ambiguous)
        {
            Add(new(ModelCode.UnnamedResponse, "Map the default response name explicitly.", [response],
                ModelSeverity.Unverified, name));
        }

        if (response.IsLatent)
        {
            Add(new(ModelCode.ResponseMismatch, "Use an observed variable for the response.", [response], sourceName: name));
        }
        else if (!ambiguous && mapped != response)
        {
            Add(new(ModelCode.ResponseMismatch, "Map the response to the intended variable.",
                mapped is null ? [response] : [response, mapped], sourceName: name));
        }

        HashSet<DagVariable> predictors = [];
        AddDesign(spec.Design.Schema, null);
        foreach (var block in spec.Varying)
        {
            AddSource(block.Groups.Name, SourceRole.Group, block: block);
            AddDesign(block.Design.Schema, block);
            Unsupported(block.Groups.Name, "Specify a within-group or population target for varying coefficients.");
        }

        if (spec.Offset is { } offset)
        {
            AddSource(offset.Name, SourceRole.Offset);
            Unsupported(offset.Name, "Specify the causal role of the offset or exposure.");
        }

        if (spec.Response is BinomialResponse counts)
        {
            var nonUnit = HasNonUnitTrials(counts);
            if (counts.TrialsName is { } trials)
            {
                AddSource(trials, SourceRole.Trials, dependency: nonUnit);
            }

            if (nonUnit)
            {
                Unsupported(counts.TrialsName ?? name, "Use one trial per observation or specify the unit of analysis.");
            }
        }

        Inputs = [.. graph.Variables.Where(_names.ContainsKey)];
        Predictors = [.. graph.Variables.Where(predictors.Contains)];

        void AddDesign(DesignSchema schema, VaryingBlock? block)
        {
            var terms = schema.Terms.SelectMany(term => term.Inputs.Select(input => (input, term)))
                .ToLookup(pair => pair.input, pair => pair.term);
            foreach (var group in terms)
            {
                var role = block is null ? SourceRole.Predictor : SourceRole.VaryingPredictor;
                AddSource(group.Key.Name, role, group.Key, [.. group], block);
            }
        }

        void AddSource(string source, SourceRole role, DesignInput? input = null, IReadOnlyList<Term>? terms = null,
            VaryingBlock? block = null, bool dependency = true)
        {
            var variable = _matches.GetValueOrDefault(source);
            _sources.Add(new(source, role, variable, map?.Contains(source) == true, input, terms ?? [], block));
            if (!dependency)
            {
                return;
            }

            if (variable is null)
            {
                if (input is not null)
                {
                    Add(new(ModelCode.UnknownInput, "Declare or map this predictor in the graph.", [],
                        sourceName: source, term: terms?[0]));
                }

                return;
            }

            if (_names.TryAdd(variable, source) && variable.IsLatent)
            {
                Add(new(ModelCode.LatentInput, "Use an observed variable for this input.", [variable],
                    sourceName: source, term: terms?[0]));
            }

            if (input is not null)
            {
                predictors.Add(variable);
            }
        }

        void Unsupported(string source, string message) =>
            Add(new(ModelCode.UnsupportedTerm, message, VariablesFor(source), ModelSeverity.Unverified, source));
    }

    public IReadOnlyList<DagVariable> Inputs { get; }

    public IReadOnlyList<DagVariable> Predictors { get; }

    public string NameOf(DagVariable variable) => _names[variable];

    public void CheckDeclaredInputs(IReadOnlyList<DagVariable> declared)
    {
        foreach (var variable in declared)
        {
            // A mapped latent input already has a finding with the offending source name.
            if (variable.IsLatent && !_names.ContainsKey(variable))
            {
                Add(new(ModelCode.LatentInput, "Declare only observed adjustment variables.", [variable]));
            }
        }
    }

    public void Add(ModelDiagnostic diagnostic) => _diagnostics.Add(diagnostic);

    public void CheckMissing()
    {
        _diagnostics.AddRange(FindMissing(_spec, _matches));
    }

    public static IEnumerable<ModelDiagnostic> FindMissing(RegressionSpec spec, Dictionary<string, DagVariable> matches) =>
        spec.Missing.Select(missing => new ModelDiagnostic(ModelCode.MissingValues,
            "Resolve the missing value before comparing outcomes.",
            matches.TryGetValue(missing.Input, out var variable) ? [variable] : [], sourceName: missing.Input, row: missing.Row));

    public ModelCheck Report(TotalEffectQuestion? question = null, MechanismMode? mode = null,
        IReadOnlyList<DagVariable>? declared = null, AdjustmentFormula? formula = null) =>
        new(_graph, _response, _spec, question, mode, declared, [.. _sources], Inputs, [.. _diagnostics], formula);

    private IReadOnlyList<DagVariable> VariablesFor(string name) =>
        _matches.TryGetValue(name, out var variable) ? [variable] : [];

    private static bool HasNonUnitTrials(BinomialResponse response)
    {
        for (var row = 0; row < response.Count; row++)
        {
            if (!response.MissingTrials[row] && response.Trials[row] != 1)
            {
                return true;
            }
        }

        return false;
    }
}
