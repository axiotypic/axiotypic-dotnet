// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

// Minimal adjustment sets are minimal separators in the moral graph of the ancestors of the endpoints
// in the proper back-door graph. See van der Zander, Liśkiewicz and Textor, https://doi.org/10.1016/j.artint.2018.12.006.
internal sealed class AdjustmentSearch
{
    private readonly Dag _graph;
    private readonly DagVariable _treatment;
    private readonly DagVariable _outcome;
    private readonly bool[] _ancestors;
    private readonly bool[] _eligible;
    private readonly bool[] _joined;
    private readonly Queue<DagVariable> _queue = new();

    public AdjustmentSearch(Dag backDoor, DagVariable treatment, DagVariable outcome, Func<DagVariable, bool> forbidden)
    {
        _graph = backDoor;
        _treatment = treatment;
        _outcome = outcome;
        _ancestors = new bool[backDoor.Variables.Count];
        _eligible = new bool[backDoor.Variables.Count];
        _joined = new bool[backDoor.Variables.Count];

        // Work back from both endpoints in one pass, even when they have many ancestors in common.
        _ancestors[treatment.Index] = _ancestors[outcome.Index] = true;
        for (var i = backDoor.TopologicalOrder.Count - 1; i >= 0; i--)
        {
            var variable = backDoor.TopologicalOrder[i];
            if (!_ancestors[variable.Index])
            {
                continue;
            }

            _eligible[variable.Index] = variable != treatment && variable != outcome
                && !variable.IsLatent && !forbidden(variable);
            var parents = backDoor.Parents(variable);
            for (var j = 0; j < parents.Count; j++)
            {
                _ancestors[parents[j].Index] = true;
            }
        }
    }

    public bool Exists()
    {
        var reached = new bool[_eligible.Length];
        Reach(_treatment, _eligible, reached);
        return !reached[_outcome.Index];
    }

    public IEnumerable<IReadOnlyList<DagVariable>> Enumerate()
    {
        // Split on the boundary of the component reachable from T. In every other solution at least
        // one boundary member must be absent. Branch on the first absent one, requiring all earlier ones.
        // A required member stays next to the reachable component. If the closest cut drops it, it can
        // no longer reach Y without passing that component's boundary, so no minimal completion uses it.
        var allowed = (bool[])_eligible.Clone();
        var required = new bool[allowed.Length];
        var cut = new bool[allowed.Length];
        var fromOutcome = new bool[allowed.Length];
        Stack<DagVariable> decisions = new();
        while (true)
        {
            if (ClosestCut(allowed, cut, fromOutcome) && !_graph.Variables.Any(v => required[v.Index] && !cut[v.Index]))
            {
                IReadOnlyList<DagVariable> members = [.. _graph.Variables.Where(v => cut[v.Index])];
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
    private bool ClosestCut(bool[] allowed, bool[] boundary, bool[] fromOutcome)
    {
        Reach(_treatment, allowed, boundary);
        if (boundary[_outcome.Index])
        {
            return false;
        }

        for (var i = 0; i < boundary.Length; i++)
        {
            boundary[i] &= allowed[i];
        }

        Reach(_outcome, boundary, fromOutcome);
        for (var i = 0; i < boundary.Length; i++)
        {
            boundary[i] &= fromOutcome[i];
        }

        return true;
    }

    // Each query owns its search. Reuse the queue and marks across the two searches and every branch.
    private void Reach(DagVariable start, bool[] stop, bool[] reached)
    {
        Array.Clear(reached);
        Array.Clear(_joined);
        Visit(start);
        while (_queue.TryDequeue(out var variable))
        {
            JoinFamily(variable);
            var children = _graph.Children(variable);
            for (var i = 0; i < children.Count; i++)
            {
                JoinFamily(children[i]);
            }
        }

        // In the moral graph a child and all its parents are pairwise adjacent, even when the
        // child is conditioned on. Visit each family once instead of materializing a dense clique.
        void JoinFamily(DagVariable child)
        {
            if (_ancestors[child.Index] && !_joined[child.Index])
            {
                _joined[child.Index] = true;
                Visit(child);
                var parents = _graph.Parents(child);
                for (var i = 0; i < parents.Count; i++)
                {
                    Visit(parents[i]);
                }
            }
        }

        void Visit(DagVariable variable)
        {
            if (!reached[variable.Index])
            {
                reached[variable.Index] = true;
                if (!stop[variable.Index])
                {
                    _queue.Enqueue(variable);
                }
            }
        }
    }
}
