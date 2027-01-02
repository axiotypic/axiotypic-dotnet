// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Causal;

public sealed partial class Dag
{
    /// <summary>
    /// Returns whether the graph implies independence of the endpoints without conditioning on any variable.
    /// </summary>
    /// <remarks>Gives the same answer as an empty conditioning set. Latent variables are included.</remarks>
    /// <exception cref="ArgumentNullException">An endpoint is null.</exception>
    /// <exception cref="ArgumentException">A handle does not belong to this graph, or the endpoints coincide.</exception>
    public bool IsDSeparated(DagVariable first, DagVariable second) => IsDSeparated(first, second, []);

    /// <summary>
    /// Returns whether the graph implies conditional independence of the endpoints given the supplied variables.
    /// </summary>
    /// <remarks>Reads the conditioning set once. Repeated entries have no effect. Latent variables are included.</remarks>
    /// <exception cref="ArgumentNullException">An endpoint, the conditioning set or one of its members is null.</exception>
    /// <exception cref="ArgumentException">
    /// A handle does not belong to this graph, the endpoints coincide, or the set contains an endpoint.
    /// </exception>
    public bool IsDSeparated(DagVariable first, DagVariable second, IEnumerable<DagVariable> given)
    {
        CheckEndpoints(first, second);
        ArgumentNullException.ThrowIfNull(given);
        return IsDSeparated(first, second, given, explain: false, allowColliders: true, out _);
    }

    /// <summary>
    /// Returns whether the endpoints are d-separated, and explains a negative answer with one open trail.
    /// </summary>
    /// <param name="first">The start of the trail.</param>
    /// <param name="second">The end of the trail.</param>
    /// <param name="given">Variables to condition on, read once. Repeated entries have no effect.</param>
    /// <param name="trail">One open trail, or null when the endpoints are d-separated.</param>
    /// <remarks>
    /// Time and space are linear in the size of the graph and the conditioning set. An open trail allows dependence
    /// without requiring it. To get true when a trail exists, use <see cref="TryFindOpenTrail"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An endpoint, the conditioning set or one of its members is null.</exception>
    /// <exception cref="ArgumentException">
    /// A handle does not belong to this graph, the endpoints coincide, or the set contains an endpoint.
    /// </exception>
    public bool IsDSeparated(DagVariable first, DagVariable second, IEnumerable<DagVariable> given,
        [NotNullWhen(false)] out OpenTrail? trail) => !TryFindOpenTrail(first, second, given, out trail);

    /// <summary>
    /// Finds one open trail between the endpoints given the supplied variables, and returns whether one exists.
    /// </summary>
    /// <param name="first">The start of the trail.</param>
    /// <param name="second">The end of the trail.</param>
    /// <param name="given">Variables to condition on, read once. Repeated entries have no effect.</param>
    /// <param name="trail">One open trail, or null when the endpoints are d-separated.</param>
    /// <remarks>
    /// An open trail can follow arrows in either direction, so it does not need a directed path. To ask for a directed
    /// path, use <see cref="CanReach"/>. Time and space are linear in the size of the graph and the conditioning set. An
    /// open trail allows dependence without requiring it.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An endpoint, the conditioning set or one of its members is null.</exception>
    /// <exception cref="ArgumentException">
    /// A handle does not belong to this graph, the endpoints coincide, or the set contains an endpoint.
    /// </exception>
    public bool TryFindOpenTrail(DagVariable first, DagVariable second, IEnumerable<DagVariable> given,
        [NotNullWhen(true)] out OpenTrail? trail)
    {
        CheckEndpoints(first, second);
        ArgumentNullException.ThrowIfNull(given);
        trail = FindTrail(first, second, given);
        return trail is not null;
    }

    // Adjustment first asks for any witness in the proper back-door graph. When both kinds of path
    // are open, the report can request the other kind separately without enumerating simple paths.
    internal OpenTrail? FindTrail(DagVariable first, DagVariable second, IEnumerable<DagVariable> given,
        bool allowColliders = true)
    {
        IsDSeparated(first, second, given, explain: true, allowColliders, out var trail);
        return trail;
    }

    /// <summary>
    /// Finds every variable d-connected to the start given the set, leaving the variable itself out of the set.
    /// </summary>
    /// <remarks>
    /// Reaching a conditioned endpoint Z is equivalent to reaching Z with only the other variables conditioned.
    /// The search records arrival before testing whether Z blocks further travel. If conditioning on Z opened
    /// a collider along the way, follow a directed path from the first such collider to Z instead. That path
    /// has no other conditioned node, or the collider would already have been open.
    /// </remarks>
    internal HashSet<DagVariable> FindConnected(DagVariable start, IEnumerable<DagVariable> given)
    {
        var towardGiven = MarkAncestors(start, start, given);
        var seen = new bool[checked(2 * Variables.Count)];
        Search(start, null, towardGiven, allowColliders: true, seen, predecessors: null, members: null);
        return [.. Variables.Where(v => v != start
            && (seen[new Arrival(v.Index, FromParent: false).State] || seen[new Arrival(v.Index, FromParent: true).State]))];
    }

    private bool IsDSeparated(DagVariable first, DagVariable second, IEnumerable<DagVariable> given, bool explain,
        bool allowColliders, out OpenTrail? trail)
        => IsDSeparated(first, second, MarkAncestors(first, second, given), explain, allowColliders, null, out trail);

    // Start simultaneously at every member and leave only along arrows pointing into the set.
    internal OpenTrail? FindBackDoorTrail(bool[] members, DagVariable outcome, DagVariable?[] towardGiven)
    {
        IsDSeparated(null, outcome, towardGiven, true, true, members, out var trail);
        return trail;
    }

    private bool IsDSeparated(DagVariable? first, DagVariable second, DagVariable?[]? towardGiven, bool explain,
        bool allowColliders, bool[]? members, out OpenTrail? trail)
    {
        trail = null;
        var seen = new bool[checked(2 * Variables.Count)];

        // Only an explanation needs the predecessors.
        var predecessors = explain ? new Arrival[seen.Length] : null;
        if (Search(first, second, towardGiven, allowColliders, seen, predecessors, members) is not { } end)
        {
            return true;
        }

        if (predecessors is not null)
        {
            trail = Trace(end, predecessors);
        }

        return false;

        OpenTrail Trace(Arrival end, Arrival[] links)
        {
            List<DagVariable> variables = [second];
            List<DagVariable> colliders = [];
            // Each starting arrival points to itself, even when the search began at several variables.
            while (end != links[end.State])
            {
                var previous = links[end.State];
                var variable = Variables[previous.Index];
                if (previous.FromParent && !end.FromParent)
                {
                    colliders.Add(variable);
                }

                variables.Add(variable);
                end = previous;
            }

            variables.Reverse();
            colliders.Reverse();
            return new([.. variables], [.. colliders], towardGiven ?? []);
        }
    }

    // Follows open trails until one arrives at the target, or everywhere if there is no target. Each arrival direction
    // permits different moves. See the traversal table in docs/causal-modeling.md#paths-and-adjustment.
    private Arrival? Search(DagVariable? first, DagVariable? target, DagVariable?[]? towardGiven, bool allowColliders,
        bool[] seen, Arrival[]? predecessors, bool[]? members)
    {
        Queue<Arrival> pending = new();
        if (first is not null)
        {
            Start(first.Index);
        }
        else
        {
            for (var i = 0; i < members!.Length; i++)
            {
                if (members[i])
                {
                    Start(i);
                }
            }
        }

        while (pending.TryDequeue(out var current))
        {
            var index = current.Index;
            if (index == target?.Index)
            {
                return current;
            }

            var next = towardGiven?[index];
            var conditioned = next?.Index == index;
            if (current.FromParent ? next is not null && allowColliders : !conditioned)
            {
                Visit(_parents[index], false, current);
            }

            if (!conditioned && members?[index] != true)
            {
                Visit(_children[index], true, current);
            }
        }

        return null;

        void Start(int index)
        {
            var start = new Arrival(index, FromParent: false);
            seen[start.State] = true;
            if (predecessors is not null)
            {
                predecessors[start.State] = start;
            }

            pending.Enqueue(start);
        }

        void Visit(IReadOnlyList<DagVariable> neighbors, bool forward, Arrival previous)
        {
            for (var i = 0; i < neighbors.Count; i++)
            {
                var arrival = new Arrival(neighbors[i].Index, forward);
                if (!seen[arrival.State])
                {
                    seen[arrival.State] = true;
                    if (predecessors is not null)
                    {
                        predecessors[arrival.State] = previous;
                    }

                    pending.Enqueue(arrival);
                }
            }
        }
    }

    private DagVariable?[]? MarkAncestors(DagVariable first, DagVariable second, IEnumerable<DagVariable> given)
    {
        // With no conditioning, no collider opens. Wait for the first member before allocating routes.
        DagVariable?[]? towardGiven = null;
        Queue<DagVariable> pending = new();
        foreach (var variable in given)
        {
            var index = IndexOf(variable, nameof(given));
            if (variable == first || variable == second)
            {
                throw new ArgumentException("The conditioning set must exclude both endpoints.", nameof(given));
            }

            towardGiven ??= new DagVariable?[Variables.Count];
            if (towardGiven[index] is null)
            {
                towardGiven[index] = variable;
                pending.Enqueue(variable);
            }
        }

        if (towardGiven is null)
        {
            return null;
        }

        // Each conditioned node points to itself. Each other marked node points one step closer to the set.
        while (pending.TryDequeue(out var child))
        {
            var parents = _parents[child.Index];
            for (var i = 0; i < parents.Count; i++)
            {
                var parent = parents[i];
                if (towardGiven[parent.Index] is null)
                {
                    towardGiven[parent.Index] = child;
                    pending.Enqueue(parent);
                }
            }
        }

        return towardGiven;
    }

    private readonly record struct Arrival(int Index, bool FromParent)
    {
        public int State => 2 * Index + (FromParent ? 1 : 0);
    }
}
