// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

// Minimal adjustment sets are minimal separators in the moral graph of the ancestors of the endpoints
// in the proper back-door graph. See van der Zander, Liśkiewicz and Textor, https://doi.org/10.1016/j.artint.2018.12.006.
internal sealed class AdjustmentSearch
{
    private readonly Dag _graph;
    private readonly Variable _treatment;
    private readonly Variable _outcome;
    private readonly bool[] _ancestors;
    private readonly bool[] _eligible;

    public AdjustmentSearch(Dag backDoor, Variable treatment, Variable outcome, Func<Variable, bool> forbidden)
    {
        _graph = backDoor;
        _treatment = treatment;
        _outcome = outcome;
        _ancestors = new bool[backDoor.Variables.Count];
        _eligible = new bool[backDoor.Variables.Count];
        foreach (var variable in backDoor.Ancestors(treatment).Concat(backDoor.Ancestors(outcome)))
        {
            _ancestors[variable.Index] = true;
            _eligible[variable.Index] = !variable.IsLatent && !forbidden(variable);
        }

        _ancestors[treatment.Index] = _ancestors[outcome.Index] = true;
        _eligible[treatment.Index] = _eligible[outcome.Index] = false;
    }

    public bool Exists() => _graph.IsDSeparated(_treatment, _outcome, _graph.Variables.Where(v => _eligible[v.Index]));

    public IEnumerable<IReadOnlyList<Variable>> Enumerate()
    {
        // Split on the boundary of the component reachable from T. In every other solution at least
        // one boundary member must be absent. Branch on the first absent one, requiring all earlier ones.
        // A required member stays next to the reachable component. If the closest cut drops it, it can
        // no longer reach Y without passing that component's boundary, so no minimal completion uses it.
        var allowed = (bool[])_eligible.Clone();
        var required = new bool[allowed.Length];
        Stack<Variable> decisions = new();
        while (true)
        {
            var cut = ClosestCut(allowed);
            if (cut is not null && !_graph.Variables.Any(v => required[v.Index] && !cut[v.Index]))
            {
                IReadOnlyList<Variable> members = [.. _graph.Variables.Where(v => cut[v.Index])];
                yield return members;
                foreach (var member in members)
                {
                    if (!required[member.Index])
                    {
                        required[member.Index] = true;
                        decisions.Push(member);
                    }
                }
            }

            // Undo exclusions until we can let one more boundary member join the treatment side.
            while (decisions.TryPeek(out var last) && !required[last.Index])
            {
                allowed[decisions.Pop().Index] = true;
            }

            if (!decisions.TryPeek(out var next))
            {
                yield break;
            }

            required[next.Index] = false;
            allowed[next.Index] = false;
        }
    }

    // Two searches find one inclusion-minimal separator. The first stops at every eligible variable,
    // the second keeps only boundary members reachable from Y without crossing another member.
    // See https://proceedings.mlr.press/v115/van-der-zander20a.html.
    private bool[]? ClosestCut(bool[] allowed)
    {
        var boundary = Reach(_treatment, allowed);
        if (boundary[_outcome.Index])
        {
            return null;
        }

        for (var i = 0; i < boundary.Length; i++)
        {
            boundary[i] &= allowed[i];
        }

        var fromOutcome = Reach(_outcome, boundary);
        for (var i = 0; i < boundary.Length; i++)
        {
            boundary[i] &= fromOutcome[i];
        }

        return boundary;
    }

    private bool[] Reach(Variable start, bool[] stop)
    {
        var reached = new bool[stop.Length];
        var joined = new bool[stop.Length];
        Queue<Variable> queue = new();
        Visit(start);
        while (queue.TryDequeue(out var variable))
        {
            JoinFamily(variable);
            foreach (var child in _graph.Children(variable))
            {
                JoinFamily(child);
            }
        }

        return reached;

        // In the moral graph a child and all its parents are pairwise adjacent, even when the
        // child is conditioned on. Visit each family once instead of materializing a dense clique.
        void JoinFamily(Variable child)
        {
            if (_ancestors[child.Index] && !joined[child.Index])
            {
                joined[child.Index] = true;
                Visit(child);
                foreach (var parent in _graph.Parents(child))
                {
                    Visit(parent);
                }
            }
        }

        void Visit(Variable variable)
        {
            if (!reached[variable.Index])
            {
                reached[variable.Index] = true;
                if (!stop[variable.Index])
                {
                    queue.Enqueue(variable);
                }
            }
        }
    }
}
