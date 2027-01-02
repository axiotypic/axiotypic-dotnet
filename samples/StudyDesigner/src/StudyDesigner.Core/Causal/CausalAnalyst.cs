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
            var choices = Sort((_candidates.Length <= MostVariablesToCompare ? GetEverySet() : GetUsefulSets(cancellationToken))
                .Select(set =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return Compare(set);
                }));
            if (!current.IsValid && choices[0] is { IsValid: true } best)
            {
                // The page offers to repair this choice, and each repair has to lead toward a valid one.
                current = current with { Faults = GetFaults(Check(current.Adjusted), best.Adjusted) };
            }

            var predictions = _dag.FindImpliedIndependencies(MostPredictions, cancellationToken);
            return new()
            {
                Inputs = _inputs,
                Impossible = _impossible,
                Effect = _effect,
                EffectArrows = [.. _graph.Arrows.Where(arrow => Reaches(Cause, arrow.From) && Reaches(arrow.To, Outcome))
                    .Select(arrow => (arrow.From, arrow.To))],
                Current = current,
                Choices = [.. choices.Select(choice => choice.Adjusted.SequenceEqual(current.Adjusted) ? current : choice)],
                ChoiceCount = 1 << _candidates.Length,
                HasAnswer = hasAnswer,
                Obstacle = hasAnswer ? null : GetObstacle(),
                FrontDoor = hasAnswer ? null : GetFrontDoor(),
                Remedies = hasAnswer ? [] : [.. GetRemedies(cancellationToken)],
                Predictions = [.. predictions.Statements.Select(statement => new Prediction(
                    GetId(statement.First), GetId(statement.Second), InOrder(statement.Given.Select(GetId))))],
                HasAllPredictions = predictions.IsComplete,
            };
        }

        private IEnumerable<IEnumerable<int>> GetEverySet() => Enumerable.Range(0, 1 << _candidates.Length)
            .Select(set => _candidates.Where((_, i) => (set & (1 << i)) != 0));

        // The valid sets that matter. The empty set and the sets of one variable show what goes wrong.
        private IEnumerable<IEnumerable<int>> GetUsefulSets(CancellationToken cancellationToken) =>
            _candidates.Select(id => new[] { id }).Append([]).Append([.. _inputs.Adjusted])
                .Concat(GetValidSets(cancellationToken).Select(set => set.ToArray()))
                .DistinctBy(set => string.Join(' ', set.Order()));

        private IEnumerable<IEnumerable<int>> GetValidSets(CancellationToken cancellationToken)
        {
            var sets = _question.FindMinimalAdjustmentSets(MostMinimalSets, cancellationToken).Sets.ToList();
            if (_question.FindOptimalAdjustmentSet().Formula is { } optimal)
            {
                sets.Add(optimal);
            }

            return sets.Select(set => set.Variables.Select(GetId)).Append(GetMeasuredCauses())
                .Concat(GetCheapestSets(cancellationToken));
        }

        // The valid set that needs the fewest people, for each number of variables. The library knows the best one for a large study.
        // In a small one, each variable also costs a degree of freedom, so a smaller set can be better. Valid sets of one size find
        // the same effect with the same degrees of freedom, and so the smallest spread is best.
        private IEnumerable<IEnumerable<int>> GetCheapestSets(CancellationToken cancellationToken)
        {
            if (_model is null || !_question.HasAdjustmentSet())
            {
                return [];
            }

            // To check every set against the rules for arrows would take long. A set that finds another effect cannot be valid.
            return GetEverySet().Select(set =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var ids = set.ToImmutableArray();
                    return (Ids: ids, Found: _model.Regress(Cause, Outcome, ids));
                })
                .Where(set => double.Abs(set.Found.Coefficient - _effect) < 1e-6).GroupBy(set => set.Ids.Length)
                .SelectMany(sets => sets.OrderBy(set => set.Found.Spread).Where(set => Check(set.Ids).Passed).Take(1))
                .Select(set => set.Ids.AsEnumerable());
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

        private FrontDoor? GetFrontDoor()
        {
            if (_question.FindFrontDoorSet().Formula is not { } found)
            {
                return null;
            }

            // The library finds a set, but not a small one. A person wants to measure and explain as few variables as possible.
            var set = Enumerable.Range(1, (1 << found.Variables.Count) - 1).OrderBy(int.PopCount)
                .Select(members => found.Variables.Where((_, i) => (members & (1 << i)) != 0).ToList())
                .First(variables => _question.CheckFrontDoor(variables).HasFormula);
            var ids = InOrder(set.Select(GetId));
            var carriers = ids.Where(id => Reaches(Cause, id)).ToImmutableArray();

            // In a linear model, the effect is a sum with one term for each carrier: what the cause does to it, times what it does
            // to the outcome.
            return new(carriers, ids.RemoveRange(carriers), _model is null ? [] : [.. carriers.Select(carrier => (
                _model.Regress(Cause, carrier, []).Coefficient,
                _model.Regress(carrier, Outcome, [Cause, .. ids.Where(id => id != carrier)]).Coefficient))]);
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
                if (_model is not null && study._model is null)
                {
                    // The change leaves so little to chance that no data can have the effects.
                    return null;
                }

                var best = Sort(study.GetValidSets(cancellationToken).Select(study.Compare)).First();
                return best.IsValid ? new(measured, isRandom, inputs with { Adjusted = [.. best.Adjusted] }, best) : null;
            }
        }

        private Choice Compare(IEnumerable<int> adjusted)
        {
            var set = InOrder(adjusted);
            var choice = new Choice
            {
                Adjusted = set,
                Faults = GetFaults(Check(set)),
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

        private AdjustmentReport Check(ImmutableArray<int> adjusted) =>
            _question.CheckAdjustment(adjusted.Select(id => _variables[id])).Report;

        private static ImmutableArray<Choice> Sort(IEnumerable<Choice> choices) =>
        [
            .. choices.OrderByDescending(choice => choice.IsValid)
                .ThenBy(choice => choice.PeopleNeeded ?? int.MaxValue)
                .ThenByDescending(choice => choice.IsValid ? double.Round(choice.Power, 12) : 0)
                .ThenBy(choice => choice.Adjusted.Length),
        ];

        // With a valid choice as the target, each fix adds one of its variables or removes one that it does not have. So a person who
        // follows the fixes gets to a valid choice, and never back to one that they had.
        private ImmutableArray<ChoiceFault> GetFaults(AdjustmentReport report, ImmutableArray<int>? target = null)
        {
            var faults = new List<ChoiceFault>();
            foreach (var found in report.Diagnostics.Where(diagnostic => !diagnostic.IsAdvisory))
            {
                var arrows = found.Arrows.Select(arrow => (GetId(arrow.From), GetId(arrow.To))).ToImmutableArray();
                var fault = found.Code switch
                {
                    AdjustmentCode.OpenBackDoor => DescribeBackDoor(found, arrows, target),
                    AdjustmentCode.BlockedCausalPath => Remove(ChoiceFaultKind.Mediator, []),
                    AdjustmentCode.OutcomeDescendant => Remove(ChoiceFaultKind.Result,
                        _graph.Follows(GetId(found.Variables[0]), Cause, Outcome) ? [Cause, Outcome] : [Outcome]),
                    AdjustmentCode.MediatorDescendant => Remove(ChoiceFaultKind.MediatorResult, [GetId(found.Path[0])]),
                    AdjustmentCode.OpenedCollider => DescribeCollider(found.Trail!, arrows, target),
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
        private ChoiceFault DescribeBackDoor(
            AdjustmentDiagnostic found, ImmutableArray<(int From, int To)> arrows, ImmutableArray<int>? target)
        {
            var path = found.Trail!.Variables.Select(GetId).ToList();
            var source = path.First(id => arrows.All(arrow => arrow.To != id));
            var canBlock = found.Variables.Select(GetId).Where(id => target?.Contains(id) != false).ToList();
            return new(source == Outcome ? ChoiceFaultKind.Reversed : ChoiceFaultKind.CommonCause, source, [], arrows,
                canBlock.Contains(source) ? source : canBlock.Count > 0 ? canBlock[0] : null);
        }

        // Two arrows of the path meet at a collider, and the path is open because the analysis adjusts for something there. A path can
        // have several colliders, so the variable and what it follows from have to come from the same one.
        private ChoiceFault DescribeCollider(
            OpenTrail trail, ImmutableArray<(int From, int To)> arrows, ImmutableArray<int>? target)
        {
            var path = trail.Variables.Select(GetId).ToList();
            var colliders = trail.Colliders.Select(GetId).ToList();

            // A valid choice closes the path. It leaves one of the colliders alone, or else it has another variable of the path.
            var closed = target is { } valid ? colliders.FindIndex(collider => !valid.Any(id => Reaches(collider, id))) : 0;
            var meeting = int.Max(closed, 0);
            var adjusted = GetId(trail.OpeningRoute(trail.Colliders[meeting])[^1]);
            var place = path.IndexOf(colliders[meeting]);
            return new(ChoiceFaultKind.Collider, adjusted, [path[place - 1], path[place + 1]], arrows,
                closed >= 0 ? adjusted : path.First(id => target!.Value.Contains(id) && !colliders.Contains(id)));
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
