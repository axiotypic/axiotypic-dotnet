// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed partial class TotalEffectQuestion
{
    /// <summary>
    /// Checks whether the supplied adjustment set identifies the total effect. Reads the input once, ignores
    /// duplicates and retains a read-only copy in declaration order. Latent members give a failing report.
    /// </summary>
    /// <exception cref="ArgumentNullException">The sequence or a member is null.</exception>
    /// <exception cref="ArgumentException">A member is an endpoint or does not belong to the graph.</exception>
    public AdjustmentCheck CheckAdjustment(params IEnumerable<DagVariable> adjustment)
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        var included = new bool[Graph.Variables.Count];
        foreach (var variable in adjustment)
        {
            ArgumentNullException.ThrowIfNull(variable, nameof(adjustment));
            if (!variable.BelongsTo(Graph.Variables) || variable == Treatment || variable == Outcome)
            {
                throw new ArgumentException("Use variables from this graph other than the endpoints.", nameof(adjustment));
            }

            included[variable.Index] = true;
        }

        IReadOnlyList<DagVariable> set = [.. Graph.Variables.Where(v => included[v.Index])];
        if (!IsSupported)
        {
            return new(this, set, Report);
        }

        List<AdjustmentDiagnostic> findings = [.. Report.Diagnostics];
        List<DagVariable> descendants = [];
        foreach (var variable in set)
        {
            if (variable.IsLatent)
            {
                findings.Add(new(Graph, AdjustmentCode.LatentInput, [variable],
                    "Replace the latent input with observed variables."));
            }
            else if (IsMediator(variable))
            {
                findings.Add(new(Graph, AdjustmentCode.BlockedCausalPath, [variable],
                    "Remove this mediator to keep the indirect effect.", path: () => CausalPath(variable)));
            }
            else if (_fromOutcome[variable.Index] is not null)
            {
                findings.Add(new(Graph, AdjustmentCode.OutcomeDescendant, [variable],
                    "Remove this descendant of the outcome.", path: () => [.. Route(variable, _fromOutcome).Reverse()]));
            }
            else if (_fromMediator[variable.Index] is not null)
            {
                findings.Add(new(Graph, AdjustmentCode.MediatorDescendant, [variable],
                    "Remove this descendant of a mediator.", path: () => [.. Route(variable, _fromMediator).Reverse()]));
            }
            else if (_fromTreatment[variable.Index] is not null)
            {
                descendants.Add(variable);
            }
        }

        var witness = _backDoor.FindTrail(Treatment, Outcome, set);
        var backDoor = witness;
        OpenTrail? collider = null;
        if (witness is { Colliders.Count: > 0 })
        {
            collider = witness;
            backDoor = _backDoor.FindTrail(Treatment, Outcome, set, allowColliders: false);
        }

        bool[]? activators = null;
        if (set.Count > 0 && (witness is not null || set.Any(Forbidden)))
        {
            // A forbidden input can also open a collider on an arrow hidden for the criterion.
            // With several inputs, a different path may disqualify a descendant from an advisory.
            if (descendants.Count > 0 && set.Count > 1)
            {
                activators = new bool[Graph.Variables.Count];
                var example = Graph.FindColliderTrail(Treatment, Outcome, set, activators);
                collider ??= example;
            }
            else
            {
                collider ??= Graph.FindColliderTrail(Treatment, Outcome, set);
            }
        }

        if (backDoor is not null)
        {
            IReadOnlyList<DagVariable> blockers = [.. backDoor.Variables
                .Where(v => v != Treatment && v != Outcome && !v.IsLatent && !Forbidden(v))];
            findings.Add(new(Graph, AdjustmentCode.OpenBackDoor, blockers,
                blockers.Count == 0 ? "No eligible variable blocks this path. Review the graph."
                    : "Try blocking this path with an observed variable and check the entire set again.", backDoor));
        }

        if (collider is not null)
        {
            findings.Add(new(Graph, AdjustmentCode.OpenedCollider, OpeningInputs(collider, set),
                "Remove the inputs that open this path and check the remaining set.", collider));
        }

        foreach (var variable in descendants)
        {
            // With just one input, an opened collider necessarily implicates that input.
            if (collider is null || activators?[variable.Index] == false)
            {
                findings.Add(new(Graph, AdjustmentCode.TreatmentDescendant, [variable],
                    "This variable follows the treatment. Check whether adjustment is needed without it."));
            }
        }

        return new(this, set, findings.Count == Report.Diagnostics.Count ? Report : new([.. findings]));
    }

    private IReadOnlyList<DagVariable> OpeningInputs(OpenTrail trail, IReadOnlyList<DagVariable> set)
    {
        if (set.Count == 1)
        {
            return set;
        }

        // OpeningRoute gives just one witness per collider. Other inputs can keep that collider open,
        // even when they lie beyond the first conditioned node. Restrict this finding to the reported trail.
        var marked = new bool[Graph.Variables.Count];
        foreach (var collider in trail.Colliders)
        {
            marked[collider.Index] = true;
        }

        Graph.MarkDescendants(marked);
        return [.. set.Where(v => marked[v.Index])];
    }
}
