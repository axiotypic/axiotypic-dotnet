// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed partial class TotalEffectQuestion
{
    /// <summary>
    /// Checks the front-door criterion for the supplied set. Reads the input once, ignores duplicates and
    /// retains a read-only copy in declaration order. Reports one path for each failed condition.
    /// </summary>
    /// <remarks>
    /// A latent endpoint, a latent member or the absence of a causal path prevents a formula.
    /// See Wienöbst, van der Zander and Liśkiewicz (2024), https://doi.org/10.1609/aaai.v38i18.30043.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The sequence or a member is null.</exception>
    /// <exception cref="ArgumentException">A member is an endpoint or does not belong to the graph.</exception>
    public FrontDoorCheck CheckFrontDoor(params IEnumerable<DagVariable> mediators)
    {
        ArgumentNullException.ThrowIfNull(mediators);
        var included = new bool[Graph.Variables.Count];
        foreach (var variable in mediators)
        {
            ArgumentNullException.ThrowIfNull(variable, nameof(mediators));
            if (!variable.BelongsTo(Graph.Variables) || variable == Treatment || variable == Outcome)
            {
                throw new ArgumentException("Use variables from this graph other than the endpoints.", nameof(mediators));
            }

            included[variable.Index] = true;
        }

        IReadOnlyList<DagVariable> set = [.. Graph.Variables.Where(v => included[v.Index])];
        List<FrontDoorDiagnostic> findings = [];
        foreach (var endpoint in new[] { Treatment, Outcome })
        {
            if (endpoint.IsLatent)
            {
                findings.Add(new(Graph, FrontDoorCode.LatentEndpoint, "Choose an observed endpoint.", [endpoint]));
            }
        }

        foreach (var variable in set)
        {
            if (variable.IsLatent)
            {
                findings.Add(new(Graph, FrontDoorCode.LatentInput, "The front-door set must be observed.", [variable]));
            }
        }

        if (IsSupported && !HasCausalPath)
        {
            findings.Add(new(Graph, FrontDoorCode.NoCausalPath, "The graph implies zero total effect.", [Treatment, Outcome]));
        }

        if (!IsSupported || !HasCausalPath)
        {
            return new(this, set, [.. findings]);
        }

        // FD(1). Stop at each member. Any route that still reaches Y misses the entire set.
        var bypass = Routes([Treatment], v => included[v.Index] ? [] : Graph.Children(v));
        if (bypass[Outcome.Index] is not null)
        {
            findings.Add(new(Graph, FrontDoorCode.UninterceptedCausalPath,
                "This causal path misses the set.", [Treatment, Outcome], [.. Route(Outcome, bypass).Reverse()]));
        }

        // FD(2). Without conditioning, an open back-door path goes up to a common cause and then down.
        var (toTreatment, toCause) = TreatmentBackDoors();
        if (set.FirstOrDefault(v => toCause[v.Index] is not null) is { } member)
        {
            var branch = Route(member, toCause).ToArray();
            findings.Add(new(Graph, FrontDoorCode.TreatmentBackDoor,
                "An open back-door path connects the treatment to this member.", [member],
                [.. Route(branch[^1], toTreatment).Reverse(), .. branch.Reverse().Skip(1)]));
        }

        // FD(3). Remove every outgoing arrow of the set, including on routes that open colliders.
        // Conditioning on T can open a path even if FD(2) has already failed.
        var towardGiven = Routes([Treatment], v => included[v.Index] ? [] : Graph.Parents(v));
        if (Graph.FindBackDoorTrail(included, Outcome, towardGiven) is { } trail)
        {
            findings.Add(new(Graph, FrontDoorCode.OutcomeBackDoor,
                "This back-door path to the outcome stays open given the treatment.", [trail.Variables[0]], trail.Variables));
        }

        return new(this, set, [.. findings]);
    }

    /// <summary>
    /// Finds one observed front-door set in linear time, without minimizing its size. Returns no formula
    /// for a latent endpoint, when there is no causal path or when no observed set satisfies the rule.
    /// </summary>
    public FrontDoorCheck FindFrontDoorSet()
    {
        if (!IsSupported || !HasCausalPath)
        {
            return CheckFrontDoor();
        }

        // Algorithms 1 and 2 of Wienöbst et al. (2024). Start with the observed ancestors of Y
        // that pass FD(2). A variable outside the ancestors cannot intercept a causal path or
        // block a back-door path from a remaining member to Y.
        var (_, toCause) = TreatmentBackDoors();
        var allowed = new bool[Graph.Variables.Count];
        foreach (var v in Graph.Variables)
        {
            allowed[v.Index] = !v.IsLatent && v != Treatment && v != Outcome
                && _toOutcome[v.Index] is not null && toCause[v.Index] is null;
        }

        ExcludeOutcomeBackDoors(allowed);
        var check = CheckFrontDoor(Graph.Variables.Where(v => allowed[v.Index]));
        if (check.Formula is not null)
        {
            return check;
        }

        // This set contains every possible member on a causal path. A missed path rules out all sets.
        var missed = check.Report.Diagnostics.Single(d => d.Code == FrontDoorCode.UninterceptedCausalPath);
        return new(this, [], [new(Graph, FrontDoorCode.NoFrontDoorSet,
            "No eligible variable intercepts this causal path.", [Treatment, Outcome], missed.Path)]);
    }

    private (DagVariable?[] ToTreatment, DagVariable?[] ToCause) TreatmentBackDoors()
    {
        var toTreatment = Routes([Treatment], Graph.Parents);
        var causes = Graph.Variables.Where(v => v != Treatment && toTreatment[v.Index] is not null);
        return (toTreatment, Routes(causes, v => v == Treatment ? [] : Graph.Children(v)));
    }

    private void ExcludeOutcomeBackDoors(bool[] allowed)
    {
        // Work backward from Y through excluded variables. Following an arrow to a child proves
        // that the child has a back door to Y. Going up to a parent must wait until that parent
        // is excluded, since a member would cut the arrow. T blocks a noncollider. Any member
        // that could reach an ancestor of T along a back door has already failed FD(2).
        var upstream = new bool[allowed.Length];
        var downstream = new bool[allowed.Length];
        Queue<(DagVariable Variable, bool VisitParents)> pending = new();
        upstream[Outcome.Index] = true;
        pending.Enqueue((Outcome, true));
        while (pending.TryDequeue(out var step))
        {
            var (variable, visitParents) = step;
            if (variable == Treatment)
            {
                continue;
            }

            if (visitParents)
            {
                foreach (var parent in Graph.Parents(variable))
                {
                    if (!upstream[parent.Index])
                    {
                        upstream[parent.Index] = true;
                        if (!allowed[parent.Index])
                        {
                            pending.Enqueue((parent, true));
                        }
                    }
                }
            }

            foreach (var child in Graph.Children(variable))
            {
                var index = child.Index;
                if (!downstream[index])
                {
                    downstream[index] = true;
                    pending.Enqueue((child, allowed[index] && upstream[index]));
                    allowed[index] = false;
                }
            }
        }
    }
}
