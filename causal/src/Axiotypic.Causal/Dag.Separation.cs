// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Causal;

public sealed partial class Dag
{
    /// <summary>
    /// Returns whether the graph implies conditional independence of the endpoints given the supplied variables.
    /// </summary>
    /// <remarks>Reads the conditioning set once. Repeated entries have no effect. Latent variables are included.</remarks>
    /// <exception cref="ArgumentNullException">The conditioning set is null.</exception>
    /// <exception cref="ArgumentException">
    /// A handle does not belong to this graph, the endpoints coincide, or the set contains an endpoint.
    /// </exception>
    public bool IsDSeparated(Variable first, Variable second, IEnumerable<Variable> given)
    {
        return IsDSeparated(first, second, given, out _);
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
    /// without requiring it.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The conditioning set is null.</exception>
    /// <exception cref="ArgumentException">
    /// A handle does not belong to this graph, the endpoints coincide, or the set contains an endpoint.
    /// </exception>
    public bool IsDSeparated(Variable first, Variable second, IEnumerable<Variable> given,
        [NotNullWhen(false)] out OpenTrail? trail)
    {
        CheckEndpoints(first, second);
        ArgumentNullException.ThrowIfNull(given);
        trail = FindTrail(first, second, given);
        return trail is null;
    }

    // Adjustment first asks for any witness in the proper back-door graph. When both kinds of path
    // are open, the report can request the other kind separately without enumerating simple paths.
    internal OpenTrail? FindTrail(Variable first, Variable second, IEnumerable<Variable> given, bool allowColliders = true)
    {
        var towardGiven = MarkAncestors(first, second, given);

        // Each arrival direction permits different moves. Queue each state at most once and retain its predecessor.
        // See the traversal table in docs/causal-modeling.md#paths-and-adjustment.
        var fromParent = new Arrival?[Variables.Count];
        var fromChild = new Arrival?[Variables.Count];
        Queue<Arrival> pending = new();
        var start = new Arrival(first, FromParent: false);
        fromChild[first.Index] = start;
        pending.Enqueue(start);
        while (pending.TryDequeue(out var current))
        {
            if (current.Node == second)
            {
                return Trace(current);
            }

            var index = current.Node.Index;
            var marked = towardGiven[index] is not null;
            var conditioned = towardGiven[index] == current.Node;
            if (current.FromParent ? marked && allowColliders : !conditioned)
            {
                Visit(_parents[index], false, current);
            }

            if (!conditioned)
            {
                Visit(_children[index], true, current);
            }
        }

        return null;

        void Visit(IReadOnlyList<Variable> neighbors, bool forward, Arrival previous)
        {
            var predecessors = forward ? fromParent : fromChild;
            foreach (var neighbor in neighbors)
            {
                if (predecessors[neighbor.Index] is null)
                {
                    predecessors[neighbor.Index] = previous;
                    pending.Enqueue(new(neighbor, forward));
                }
            }
        }

        OpenTrail Trace(Arrival end)
        {
            List<Variable> variables = [end.Node];
            List<Variable> colliders = [];
            while (end != start)
            {
                var predecessors = end.FromParent ? fromParent : fromChild;
                var previous = predecessors[end.Node.Index]!.Value;
                if (previous.FromParent && !end.FromParent)
                {
                    colliders.Add(previous.Node);
                }

                variables.Add(previous.Node);
                end = previous;
            }

            variables.Reverse();
            colliders.Reverse();
            return new([.. variables], [.. colliders], towardGiven);
        }
    }

    private Variable?[] MarkAncestors(Variable first, Variable second, IEnumerable<Variable> given)
    {
        // Each conditioned node points to itself. Each other marked node points one step closer to the set.
        var towardGiven = new Variable?[Variables.Count];
        Queue<Variable> pending = new();
        foreach (var variable in given)
        {
            var index = IndexOf(variable, nameof(given));
            if (variable == first || variable == second)
            {
                throw new ArgumentException("The conditioning set must exclude both endpoints.", nameof(given));
            }

            if (towardGiven[index] is null)
            {
                towardGiven[index] = variable;
                pending.Enqueue(variable);
            }
        }

        while (pending.TryDequeue(out var child))
        {
            foreach (var parent in _parents[child.Index])
            {
                if (towardGiven[parent.Index] is null)
                {
                    towardGiven[parent.Index] = child;
                    pending.Enqueue(parent);
                }
            }
        }

        return towardGiven;
    }

    private readonly record struct Arrival(Variable Node, bool FromParent);
}
