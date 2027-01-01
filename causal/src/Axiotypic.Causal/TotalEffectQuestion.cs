// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>One treatment and outcome on an immutable graph, for adjustment and front-door queries.</summary>
/// <remarks>
/// The endpoints and members of a proposed set must be observed. Latent variables remain in all graph searches.
/// See Shpitser, VanderWeele and Robins (2010), https://arxiv.org/abs/1203.3515.
/// </remarks>
public sealed partial class TotalEffectQuestion
{
    private readonly Dag _backDoor;
    private readonly DagVariable?[] _fromTreatment;
    private readonly DagVariable?[] _toOutcome;
    private readonly DagVariable?[] _fromOutcome;
    private readonly DagVariable?[] _fromMediator;

    internal TotalEffectQuestion(Dag graph, DagVariable treatment, DagVariable outcome)
    {
        Graph = graph;
        Treatment = treatment;
        Outcome = outcome;
        _fromTreatment = Routes([treatment], graph.Children);
        _toOutcome = Routes([outcome], graph.Parents);
        _backDoor = graph.WithoutCausalArrows(treatment, _toOutcome);

        // With no directed path even a descendant of the outcome can be necessary for adjustment.
        _fromOutcome = Routes(HasCausalPath ? [outcome] : [], graph.Children);
        _fromMediator = Routes(graph.Variables.Where(IsMediator), graph.Children);

        List<AdjustmentDiagnostic> diagnostics = [];
        foreach (var endpoint in new[] { treatment, outcome })
        {
            if (endpoint.IsLatent)
            {
                diagnostics.Add(new(graph, AdjustmentCode.LatentEndpoint, [endpoint],
                    "Choose an observed endpoint. Adjustment needs both treatment and outcome measurements."));
            }
        }

        if (diagnostics.Count == 0 && !HasCausalPath)
        {
            diagnostics.Add(new(graph, AdjustmentCode.NoCausalPath, [treatment, outcome],
                "The graph implies zero total effect. Check the arrow directions before interpreting the comparison."));
        }

        Report = new([.. diagnostics]);
    }

    /// <summary>Gets the original graph with all arrows intact.</summary>
    public Dag Graph { get; }

    /// <summary>Gets the treatment whose total effect is in question.</summary>
    public DagVariable Treatment { get; }

    /// <summary>Gets the outcome of interest.</summary>
    public DagVariable Outcome { get; }

    /// <summary>Gets whether both endpoints are observed, independently of whether adjustment is possible.</summary>
    public bool IsSupported => Report.Passed;

    /// <summary>Gets the endpoint diagnostics, including any advisory about the absence of a causal path.</summary>
    public AdjustmentReport Report { get; }

    /// <summary>Gets whether a directed path leads from the treatment to the outcome.</summary>
    /// <remarks>
    /// Without one, the graph implies zero total effect. This reads the arrows alone, so it can be true for a latent
    /// endpoint, where <see cref="IsSupported"/> is false. It does not say that the effect is identified or that an
    /// adjustment set exists. Use <see cref="HasAdjustmentSet"/> for the second question. It is also not d-connection. A
    /// common cause can leave an open trail between two variables when no directed path joins them.
    /// </remarks>
    public bool HasCausalPath => _toOutcome[Treatment.Index] is not null;

    private bool IsMediator(DagVariable v) => v != Treatment && v != Outcome
        && _fromTreatment[v.Index] is not null && _toOutcome[v.Index] is not null;

    private bool Forbidden(DagVariable v) => _fromOutcome[v.Index] is not null || _fromMediator[v.Index] is not null;

    // Both criteria accept a sequence once and report each member in declaration order.
    // Latent members belong in the report, while foreign handles and endpoints are argument errors.
    private (IReadOnlyList<DagVariable> Set, bool[] Included) ReadSet(IEnumerable<DagVariable> variables, string name)
    {
        var included = new bool[Graph.Variables.Count];
        foreach (var variable in variables)
        {
            ArgumentNullException.ThrowIfNull(variable, name);
            if (!variable.BelongsTo(Graph.Variables) || variable == Treatment || variable == Outcome)
            {
                throw new ArgumentException("Use variables from this graph other than the endpoints.", name);
            }

            included[variable.Index] = true;
        }

        return ([.. Graph.Variables.Where(v => included[v.Index])], included);
    }

    // Each root points to itself. Sharing route prefixes keeps even a long chain linear in space.
    private DagVariable?[] Routes(IEnumerable<DagVariable> roots,
        Func<DagVariable, IReadOnlyList<DagVariable>> neighbors)
    {
        var previous = new DagVariable?[Graph.Variables.Count];
        Queue<DagVariable> queue = new();
        foreach (var root in roots)
        {
            previous[root.Index] = root;
            queue.Enqueue(root);
        }

        while (queue.TryDequeue(out var current))
        {
            var adjacent = neighbors(current);
            for (var i = 0; i < adjacent.Count; i++)
            {
                var next = adjacent[i];
                if (previous[next.Index] is null)
                {
                    previous[next.Index] = current;
                    queue.Enqueue(next);
                }
            }
        }

        return previous;
    }

    private static IEnumerable<DagVariable> Route(DagVariable start, DagVariable?[] towardRoot)
    {
        var current = start;
        while (true)
        {
            yield return current;
            var next = towardRoot[current.Index]!;
            if (next == current)
            {
                yield break;
            }

            current = next;
        }
    }

    private IReadOnlyList<DagVariable> CausalPath(DagVariable mediator) =>
        [.. Route(mediator, _fromTreatment).Reverse(), .. Route(mediator, _toOutcome).Skip(1)];
}
