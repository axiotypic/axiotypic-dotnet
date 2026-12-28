// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Content;

namespace Axiotypic.Causal;

/// <summary>An immutable directed acyclic graph, including isolated and latent variables.</summary>
/// <remarks>
/// The graph owns its read-only lists. Queries accept only the original handles from declarations in this snapshot.
/// All traversals use explicit queues or stacks, including those for long chains.
/// </remarks>
public sealed partial class Dag : IContentSource
{
    private readonly IReadOnlyList<DagVariable>[] _parents;
    private readonly IReadOnlyList<DagVariable>[] _children;

    internal Dag(IReadOnlyList<DagVariable> variables, IReadOnlyList<DagVariable>[] parents,
        IReadOnlyList<DagVariable>[] children, IReadOnlyList<DagVariable> topologicalOrder)
    {
        Variables = variables;
        _parents = parents;
        _children = children;
        TopologicalOrder = topologicalOrder;
    }

    /// <summary>Gets all variables in declaration order.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>Gets all variables in a stable order with each parent before its children.</summary>
    public IReadOnlyList<DagVariable> TopologicalOrder { get; }

    /// <summary>Returns the direct causes of a variable in arrow declaration order.</summary>
    /// <exception cref="ArgumentException">The variable does not belong to this graph.</exception>
    public IReadOnlyList<DagVariable> Parents(DagVariable variable) => _parents[IndexOf(variable)];

    /// <summary>Returns the direct effects of a variable in arrow declaration order.</summary>
    /// <exception cref="ArgumentException">The variable does not belong to this graph.</exception>
    public IReadOnlyList<DagVariable> Children(DagVariable variable) => _children[IndexOf(variable)];

    /// <summary>Returns all variables that can reach this one by following one or more arrows, nearest first.</summary>
    /// <exception cref="ArgumentException">The variable does not belong to this graph.</exception>
    public IReadOnlyList<DagVariable> Ancestors(DagVariable variable)
    {
        return [.. Traverse(IndexOf(variable), _parents)];
    }

    /// <summary>Returns all variables reachable from this one by following one or more arrows, nearest first.</summary>
    /// <exception cref="ArgumentException">The variable does not belong to this graph.</exception>
    public IReadOnlyList<DagVariable> Descendants(DagVariable variable)
    {
        return [.. Traverse(IndexOf(variable), _children)];
    }

    /// <summary>Returns whether a directed path leads from the first variable to the second.</summary>
    /// <exception cref="ArgumentException">The endpoints coincide or one does not belong to this graph.</exception>
    public bool CanReach(DagVariable first, DagVariable second)
    {
        CheckEndpoints(first, second);
        return Traverse(first.Index, _children).Contains(second);
    }

    /// <summary>
    /// Enumerates at most <paramref name="limit"/> simple paths from the first variable to the second, including both
    /// endpoints. A path can follow arrows in either direction and visits no variable twice.
    /// </summary>
    /// <remarks>
    /// Each path is read-only. The search considers parents before children, in arrow declaration order.
    /// The number of paths can grow exponentially. A limit of zero returns no paths.
    /// </remarks>
    /// <exception cref="ArgumentException">The endpoints coincide or one does not belong to this graph.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative.</exception>
    public IEnumerable<IReadOnlyList<DagVariable>> SimplePaths(DagVariable first, DagVariable second, int limit)
    {
        CheckEndpoints(first, second);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        return limit == 0 ? [] : EnumeratePaths(first, second, limit);
    }

    /// <summary>Lists the arrows, and then the variables that have none. Markdown gets a Mermaid diagram instead.</summary>
    /// <remarks>
    /// Each latent variable says so, and has a dashed outline in the diagram. An ID cannot act as markup in either form. Mermaid
    /// refuses a very large diagram, so Markdown also gets the list if there are more than 500 arrows or the diagram is longer
    /// than 50,000 characters. <see cref="ContentOptions.MaxRows"/> does not shorten the list, because a graph without some of its
    /// arrows makes other assumptions.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return GraphText.Describe(this);
    }

    /// <summary>Writes the list of arrows as plain text, with an escape for each control character in an ID.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    private int IndexOf(DagVariable variable, [CallerArgumentExpression(nameof(variable))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(variable, name);
        if (!variable.BelongsTo(Variables))
        {
            throw new ArgumentException("The variable does not belong to this graph.", name);
        }

        return variable.Index;
    }

    private void CheckEndpoints(DagVariable first, DagVariable second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        IndexOf(first);
        IndexOf(second);
        if (first == second)
        {
            throw new ArgumentException("The endpoints must be distinct.", nameof(second));
        }
    }

    private static IEnumerable<DagVariable> Traverse(int start, IReadOnlyList<DagVariable>[] neighbors)
    {
        var seen = new bool[neighbors.Length];
        seen[start] = true;
        Queue<int> pending = new();
        pending.Enqueue(start);
        while (pending.TryDequeue(out var current))
        {
            foreach (var next in neighbors[current])
            {
                if (!seen[next.Index])
                {
                    seen[next.Index] = true;
                    pending.Enqueue(next.Index);
                    yield return next;
                }
            }
        }
    }

    private IEnumerable<IReadOnlyList<DagVariable>> EnumeratePaths(DagVariable first, DagVariable second, int limit)
    {
        var onPath = new bool[Variables.Count];
        var next = new int[Variables.Count];
        bool[]? reachable = null;
        Queue<DagVariable>? pending = null;
        var searched = false;
        List<DagVariable> path = [first];
        onPath[first.Index] = true;
        while (limit > 0 && path.Count > 0)
        {
            var index = path[^1].Index;
            var parents = _parents[index];
            var children = _children[index];
            var position = next[index]++;
            if (position == parents.Count + children.Count)
            {
                path.RemoveAt(path.Count - 1);
                onPath[index] = false;
                next[index] = 0;
                searched = false;
                continue;
            }

            var neighbor = position < parents.Count ? parents[position] : children[position - parents.Count];
            if (neighbor == second)
            {
                yield return [.. path, second];
                limit--;
            }
            else if (!onPath[neighbor.Index])
            {
                // At a fork, rule out branches cut off by the current path. Otherwise even a limit of one
                // could visit every permutation of a dense dead end. A chain needs no extra search.
                if (parents.Count + children.Count > 2 && !CanFinish(neighbor))
                {
                    continue;
                }

                onPath[neighbor.Index] = true;
                path.Add(neighbor);
                searched = false;
            }
        }

        bool CanFinish(DagVariable candidate)
        {
            // A failed search found the whole component containing the destination. Reuse it
            // for the remaining branches until the path changes.
            reachable ??= new bool[onPath.Length];
            if (searched)
            {
                return reachable[candidate.Index];
            }

            Array.Clear(reachable);
            pending ??= new();
            pending.Clear();
            pending.Enqueue(second);
            reachable[second.Index] = true;
            while (pending.TryDequeue(out var current))
            {
                if (Visit(_parents[current.Index]) || Visit(_children[current.Index]))
                {
                    return true;
                }
            }

            searched = true;
            return false;

            bool Visit(IReadOnlyList<DagVariable> neighbors)
            {
                for (var i = 0; i < neighbors.Count; i++)
                {
                    var neighbor = neighbors[i];
                    if (neighbor == candidate)
                    {
                        return true;
                    }

                    if (!onPath[neighbor.Index] && !reachable[neighbor.Index])
                    {
                        reachable[neighbor.Index] = true;
                        pending.Enqueue(neighbor);
                    }
                }

                return false;
            }
        }
    }
}
