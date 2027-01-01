// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Causal;
using Axiotypic.Statistics;

namespace StudyDesigner.Core.Causal;

/// <summary>
/// Asks Axiotypic.Causal which analyses answer a question, and Axiotypic.Statistics how many people each of them needs. It keeps
/// the last results, because dragging a variable to another place does not change them. One analyst serves one caller at a time.
/// </summary>
public sealed class CausalAnalyst
{
    // Ten variables give 1024 choices. With more, only the useful ones are compared.
    private const int MostVariablesToCompare = 10;
    private const int MostMinimalSets = 50;
    private const int MostPredictions = 100;

    // An effect this small comes from paths that cancel, up to rounding.
    internal const double SmallestEffect = 1e-9;

    private CausalAnalysis? _last;

    /// <summary>Answers the question of the inputs.</summary>
    /// <param name="inputs">Inputs without problems.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public CausalAnalysis Analyze(CausalInputs inputs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.GetProblems() is not [])
        {
            throw new ArgumentException("The inputs are not complete.", nameof(inputs));
        }

        _last = _last is { } last && last.Inputs.HasSameResults(inputs)
            ? last with
            {
                Inputs = inputs,
                Remedies = [.. last.Remedies.Select(remedy => remedy with
                {
                    Inputs = remedy.Inputs with { Graph = remedy.Inputs.Graph.WithPlacesOf(inputs.Graph) },
                })],
            }
            : new Study(inputs).Analyze(cancellationToken);
        return _last;
    }

    /// <summary>A question about one graph.</summary>
    private sealed class Study
    {
        private readonly CausalInputs _inputs;
        private readonly CausalGraph _graph;
        private readonly Dictionary<int, DagVariable> _variables;
        private readonly Dag _dag;
        private readonly TotalEffectQuestion _question;
        private readonly LinearModel? _model;
        private readonly (int Variable, double Explained)? _impossible;
        private readonly double _effect;
        private readonly ImmutableArray<int> _candidates;

        public Study(CausalInputs inputs)
        {
            (_inputs, _graph) = (inputs, inputs.Graph);
            _dag = _graph.ToDag();
            var byName = _dag.Variables.ToDictionary(variable => variable.Id);
            _variables = _graph.Variables.ToDictionary(variable => variable.Id, variable => byName[variable.Name]);
            _question = _dag.TotalEffect(_variables[Cause], _variables[Outcome]);
            _model = LinearModel.Create(_graph, _dag, out _impossible);
            _effect = _model is null ? double.NaN : _graph.GetEffect(Cause, Outcome);
            _candidates = [.. inputs.Others.Where(variable => variable.IsMeasured).Select(variable => variable.Id)];
        }

        private int Cause => _inputs.Cause!.Value;

        private int Outcome => _inputs.Outcome!.Value;

        public CausalAnalysis Analyze(CancellationToken cancellationToken)
        {
            var current = Compare(_inputs.Adjusted);
            var hasAnswer = _question.HasAdjustmentSet();
            var choices = GetChoices(cancellationToken);
            var predictions = _dag.ImpliedIndependencies(MostPredictions, cancellationToken);
            return new()
            {
                Inputs = _inputs,
                Impossible = _impossible,
                Effect = _effect,
                EffectArrows = [.. _graph.Arrows.Where(arrow => Reaches(Cause, arrow.From) && Reaches(arrow.To, Outcome))
                    .Select(arrow => (arrow.From, arrow.To))],
                Current = current,
                Choices = choices,
                ChoiceCount = 1 << _candidates.Length,
                HasAnswer = hasAnswer,
                Obstacle = hasAnswer ? null : GetObstacle(),
                Remedies = hasAnswer ? [] : [.. GetRemedies(cancellationToken)],
                Predictions = [.. predictions.Statements.Select(statement => new Prediction(
                    GetId(statement.First), GetId(statement.Second), InOrder(statement.Given.Select(GetId))))],
                HasAllPredictions = predictions.IsComplete,
            };
        }

        private ImmutableArray<Choice> GetChoices(CancellationToken cancellationToken) =>
            Sort((_candidates.Length <= MostVariablesToCompare ? GetEverySet() : GetUsefulSets(cancellationToken))
                .Select(set =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return Compare(set);
                }));

        private IEnumerable<IEnumerable<int>> GetEverySet() => Enumerable.Range(0, 1 << _candidates.Length)
            .Select(set => _candidates.Where((_, i) => (set & (1 << i)) != 0));

        // The library knows the smallest valid sets and the one that needs the fewest people in a large study. The empty set and
        // the sets of one variable show what goes wrong.
        private IEnumerable<IEnumerable<int>> GetUsefulSets(CancellationToken cancellationToken) =>
            _candidates.Select(id => new[] { id }).Append([]).Append([.. _inputs.Adjusted])
                .Concat(GetValidSets(cancellationToken).Select(set => set.ToArray()))
                .DistinctBy(set => string.Join(' ', set.Order()));

        private IEnumerable<IEnumerable<int>> GetValidSets(CancellationToken cancellationToken)
        {
            var sets = _question.MinimalAdjustmentSets(MostMinimalSets, cancellationToken).Sets.ToList();
            if (_question.OptimalAdjustmentSet().Formula is { } optimal)
            {
                sets.Add(optimal);
            }

            return sets.Select(set => set.Variables.Select(GetId)).Append(GetMeasuredCauses());
        }

        // If any set is valid, so is this one: everything measured that affects the cause or the outcome, but does not follow
        // from the cause. (Shpitser, VanderWeele and Robins, https://doi.org/10.48550/arXiv.1203.3515)
        private IEnumerable<int> GetMeasuredCauses() =>
            _candidates.Where(id => (Reaches(id, Cause) || Reaches(id, Outcome)) && !Reaches(Cause, id));

        // What still goes wrong with the best try. A variable can be such that both to adjust for it and to ignore it adds bias.
        private ChoiceFault GetObstacle()
        {
            var faults = Compare(GetMeasuredCauses()).Faults;
            return (faults.FirstOrDefault(fault => fault.Fix is null) ?? faults[0]) with { Fix = null };
        }

        private List<Remedy> GetRemedies(CancellationToken cancellationToken)
        {
            var hidden = _inputs.Others.Where(variable => !variable.IsMeasured).Select(variable => variable.Id).ToList();
            var remedies = hidden.Select(id => Try(id, false, Measure([id]))).OfType<Remedy>().ToList();
            if (remedies.Count == 0 && hidden.Count > 1 && Try(null, false, Measure(hidden)) is { } all)
            {
                remedies.Add(all);
            }

            if (_model?.LeaveToChance(_graph, Cause) is { } graph && Try(null, true, graph) is { } random)
            {
                remedies.Add(random);
            }

            return remedies;

            CausalGraph Measure(IEnumerable<int> ids) => ids.Aggregate(_graph, (graph, id) => graph.SetMeasured(id, true));

            Remedy? Try(int? measured, bool isRandom, CausalGraph graph)
            {
                var inputs = _inputs.WithGraph(graph);
                var study = new Study(inputs);

                // After the change, chance can add so little to a variable that no numbers are possible.
                if (!study._question.HasAdjustmentSet() || (study._impossible is not null && _impossible is null))
                {
                    return null;
                }

                // The page compares the same choices after the change, so it then has the same best one.
                var best = study.GetChoices(cancellationToken)[0];
                return new(measured, isRandom, inputs with { Adjusted = [.. best.Adjusted] }, best);
            }
        }

        private Choice Compare(IEnumerable<int> adjusted)
        {
            var set = InOrder(adjusted);
            var choice = new Choice
            {
                Adjusted = set,
                Faults = GetFaults(_question.CheckAdjustment(set.Select(id => _variables[id])).Report),
            };
            if (_model is null)
            {
                return choice;
            }

            var (finds, spread) = _model.Regress(Cause, Outcome, set);
            var test = StudyTest.ForRegression(spread, set.Length,
                finds < 0 ? AlternativeHypothesis.Less : AlternativeHypothesis.Greater, CausalInputs.Level);
            return choice with
            {
                Finds = finds,
                Spread = spread,
                Power = test.GetPower((int)_inputs.People, finds),
                PeopleNeeded = choice.IsValid && double.Abs(finds) > SmallestEffect
                    ? test.FindSize(_inputs.Target, finds, CausalInputs.MostPeople).Size
                    : null,
            };
        }

        private static ImmutableArray<Choice> Sort(IEnumerable<Choice> choices) =>
        [
            .. choices.OrderByDescending(choice => choice.IsValid)
                .ThenBy(choice => choice.PeopleNeeded ?? int.MaxValue)
                .ThenByDescending(choice => choice.IsValid ? double.Round(choice.Power, 12) : 0)
                .ThenBy(choice => choice.Adjusted.Length),
        ];

        private ImmutableArray<ChoiceFault> GetFaults(AdjustmentReport report)
        {
            var faults = new List<ChoiceFault>();
            foreach (var found in report.Diagnostics.Where(diagnostic => !diagnostic.IsAdvisory))
            {
                var arrows = found.Arrows.Select(arrow => (GetId(arrow.From), GetId(arrow.To))).ToImmutableArray();
                var fault = found.Code switch
                {
                    AdjustmentCode.OpenBackDoor => DescribeBackDoor(found, arrows),
                    AdjustmentCode.BlockedCausalPath => Remove(ChoiceFaultKind.Mediator, []),
                    AdjustmentCode.OutcomeDescendant => Remove(ChoiceFaultKind.Result,
                        _graph.Follows(GetId(found.Variables[0]), Cause, Outcome) ? [Cause, Outcome] : [Outcome]),
                    AdjustmentCode.MediatorDescendant => Remove(ChoiceFaultKind.MediatorResult, [GetId(found.Path[0])]),
                    AdjustmentCode.OpenedCollider => DescribeCollider(found.Trail!, arrows),
                    _ => throw new InvalidOperationException($"The page does not explain {found.Code}."),
                };

                // A result of the outcome is often a collider too. The second finding has the whole path, so show its arrows.
                var known = faults.FindIndex(other => other.Kind == ChoiceFaultKind.Result && other.Variable == fault.Variable);
                if (known < 0)
                {
                    faults.Add(fault);
                }
                else if (fault.Kind == ChoiceFaultKind.Collider)
                {
                    faults[known] = faults[known] with { Arrows = arrows };
                }

                ChoiceFault Remove(ChoiceFaultKind kind, ImmutableArray<int> sources) =>
                    new(kind, GetId(found.Variables[0]), sources, arrows, GetId(found.Variables[0]));
            }

            return [.. faults.OrderBy(fault => fault.Kind)];
        }

        // An open path into the cause leads back to something that affects both ends, or it comes from the outcome itself.
        private ChoiceFault DescribeBackDoor(AdjustmentDiagnostic found, ImmutableArray<(int From, int To)> arrows)
        {
            var path = found.Trail!.Variables.Select(GetId).ToList();
            var source = path.First(id => arrows.All(arrow => arrow.To != id));
            var canBlock = found.Variables.Select(GetId).ToList();
            return new(source == Outcome ? ChoiceFaultKind.Reversed : ChoiceFaultKind.CommonCause, source, [], arrows,
                canBlock.Contains(source) ? source : canBlock.Count > 0 ? canBlock[0] : null);
        }

        // The path can have several colliders. To leave out what opens one of them closes it. That is the collider itself, or a
        // variable that follows from it.
        private ChoiceFault DescribeCollider(OpenTrail trail, ImmutableArray<(int From, int To)> arrows)
        {
            var collider = trail.Colliders[0];
            var place = trail.Variables.ToList().IndexOf(collider);
            var opening = GetId(trail.OpeningRoute(collider)[^1]);
            return new(ChoiceFaultKind.Collider, opening,
                [GetId(trail.Variables[place - 1]), GetId(trail.Variables[place + 1])], arrows, opening);
        }

        private bool Reaches(int from, int to) => from == to || _dag.CanReach(_variables[from], _variables[to]);

        private int GetId(DagVariable variable) => _graph.Find(variable.Id).Id;

        private ImmutableArray<int> InOrder(IEnumerable<int> ids)
        {
            var set = ids.ToHashSet();
            return [.. _graph.Variables.Select(variable => variable.Id).Where(set.Contains)];
        }
    }
}
