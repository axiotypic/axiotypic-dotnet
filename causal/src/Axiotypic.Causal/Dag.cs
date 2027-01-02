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
        IReadOnlyList<DagVariable>[] children, IReadOnlyList<DagVariable> topologicalOrder, IReadOnlyList<DagArrow> arrows)
    {
        Variables = variables;
        Arrows = arrows;
        _parents = parents;
        _children = children;
        TopologicalOrder = topologicalOrder;
    }

    /// <summary>Gets all variables in declaration order.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>Gets each arrow once, in declaration order.</summary>
    /// <remarks>
    /// An imported graph has its arrows in the order in which the DAGitty reader declared them. The reader finishes a nested
    /// group before it connects the group to anything else, so <c>A -> { B -> C }</c> declares <c>B -> C</c> first.
    /// <see cref="ToString"/> groups arrows by cause instead, so its order can differ.
    /// </remarks>
    public IReadOnlyList<DagArrow> Arrows { get; }

    /// <summary>Gets all variables in a stable order with each parent before its children.</summary>
    public IReadOnlyList<DagVariable> TopologicalOrder { get; }

    /// <summary>Returns the direct causes of a variable in arrow declaration order.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="variable"/> is null.</exception>
    /// <exception cref="ArgumentException">The variable does not belong to this graph.</exception>
    public IReadOnlyList<DagVariable> Parents(DagVariable variable) => _parents[IndexOf(variable)];

    /// <summary>Returns the direct effects of a variable in arrow declaration order.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="variable"/> is null.</exception>
    /// <exception cref="ArgumentException">The variable does not belong to this graph.</exception>
    public IReadOnlyList<DagVariable> Children(DagVariable variable) => _children[IndexOf(variable)];

    /// <summary>Returns all variables that can reach this one by following one or more arrows, nearest first.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="variable"/> is null.</exception>
    /// <exception cref="ArgumentException">The variable does not belong to this graph.</exception>
    public IReadOnlyList<DagVariable> Ancestors(DagVariable variable)
    {
        return [.. Traverse(IndexOf(variable), _parents)];
    }

    /// <summary>Returns all variables reachable from this one by following one or more arrows, nearest first.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="variable"/> is null.</exception>
    /// <exception cref="ArgumentException">The variable does not belong to this graph.</exception>
    public IReadOnlyList<DagVariable> Descendants(DagVariable variable)
    {
        return [.. Traverse(IndexOf(variable), _children)];
    }

    /// <summary>Returns whether a directed path leads from the first variable to the second.</summary>
    /// <exception cref="ArgumentNullException">An endpoint is null.</exception>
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
    /// Finding the first path or ruling it out takes linear time in the graph size. The number of paths can
    /// grow exponentially. A limit of zero returns no paths.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An endpoint is null.</exception>
    /// <exception cref="ArgumentException">The endpoints coincide or one does not belong to this graph.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative.</exception>
    public IEnumerable<IReadOnlyList<DagVariable>> EnumerateSimplePaths(
        DagVariable first, DagVariable second, int limit) =>
        EnumerateSimplePaths(first, second, limit, CancellationToken.None);

    /// <summary>
    /// Enumerates at most <paramref name="limit"/> simple paths from the first variable to the second, including both
    /// endpoints, until the caller cancels. A path can follow arrows in either direction and visits no variable twice.
    /// </summary>
    /// <param name="first">The start of each path.</param>
    /// <param name="second">The end of each path.</param>
    /// <param name="limit">The largest number of paths to return. Zero returns none.</param>
    /// <param name="cancellationToken">
    /// Stops the enumeration. Each request for a path checks it first, even if the limit is zero or already reached. The
    /// search then checks it at every step, so it can also stop while the caller waits for the next path.
    /// </param>
    /// <remarks>
    /// The call checks its arguments at once and starts no search. It does not check the token, so a canceled token throws
    /// when the enumeration starts. Each path is read-only, and those already returned stay valid after cancellation. The
    /// search considers parents before children, in arrow declaration order. Finding the first path or ruling it out takes
    /// linear time in the graph size. The number of paths can grow exponentially.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An endpoint is null.</exception>
    /// <exception cref="ArgumentException">The endpoints coincide or one does not belong to this graph.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled. The enumeration throws this, not the call.</exception>
    public IEnumerable<IReadOnlyList<DagVariable>> EnumerateSimplePaths(
        DagVariable first, DagVariable second, int limit, CancellationToken cancellationToken) =>
        EnumerateSimplePaths(first, second, limit, null, cancellationToken);

    // Tests watch each step to cancel at a known point.
    internal IEnumerable<IReadOnlyList<DagVariable>> EnumerateSimplePaths(
        DagVariable first, DagVariable second, int limit, Action<DagVariable>? expanding, CancellationToken cancellationToken)
    {
        CheckEndpoints(first, second);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        return limit == 0 && !cancellationToken.CanBeCanceled
            ? []
            : EnumeratePaths(first, second, limit, expanding, cancellationToken);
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

    internal void MarkAncestors(bool[] marked, CancellationToken cancellationToken) =>
        MarkRelatives(marked, _parents, reverse: true, cancellationToken);

    internal void MarkDescendants(bool[] marked, CancellationToken cancellationToken = default) =>
        MarkRelatives(marked, _children, reverse: false, cancellationToken);

    // Parents precede their children. One pass in topological order marks all descendants,
    // and one in reverse order marks all ancestors, even when the starting variables overlap.
    private void MarkRelatives(bool[] marked, IReadOnlyList<DagVariable>[] neighbors, bool reverse,
        CancellationToken cancellationToken)
    {
        for (var i = 0; i < TopologicalOrder.Count; i++)
        {
            if ((i & 255) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var index = (reverse ? TopologicalOrder[^(i + 1)] : TopologicalOrder[i]).Index;
            if (!marked[index])
            {
                continue;
            }

            var adjacent = neighbors[index];
            for (var j = 0; j < adjacent.Count; j++)
            {
                if ((j & 255) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                marked[adjacent[j].Index] = true;
            }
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

    private IEnumerable<IReadOnlyList<DagVariable>> EnumeratePaths(DagVariable first, DagVariable second, int limit,
        Action<DagVariable>? expanding, CancellationToken cancellationToken)
    {
        // Check first, because the search needs arrays as long as the list of variables.
        cancellationToken.ThrowIfCancellationRequested();
        if (limit == 0)
        {
            yield break;
        }

        // If only one neighbor leads to the destination, a path that reaches it must finish
        // immediately. Even a dense component hanging off that neighbor can be skipped.
        var lastNeighbor = (_parents[second.Index], _children[second.Index]) switch
        {
            ([var parent], []) => parent,
            ([], [var child]) => child,
            _ => null
        };
        var blocked = new bool[Variables.Count];
        var next = new int[Variables.Count];
        List<DagVariable> path = [first];
        List<int> deadEnds = [];
        var successfulDepth = 0;
        blocked[first.Index] = true;
        while (true)
        {
            // This also runs when the caller asks for the next path, and before the search reports that it has ended.
            cancellationToken.ThrowIfCancellationRequested();
            if (limit == 0 || path.Count == 0)
            {
                yield break;
            }

            expanding?.Invoke(path[^1]);
            var index = path[^1].Index;
            var parents = _parents[index];
            var children = _children[index];
            var position = next[index]++;
            if (position == parents.Count + children.Count)
            {
                // Until a path succeeds this is ordinary depth-first search. A failed branch
                // can reach the destination only through a vertex still on the stack.
                if (path.Count == successfulDepth)
                {
                    // Removing a vertex on a successful path can open those branches again.
                    blocked[index] = false;
                    successfulDepth--;
                    foreach (var deadEnd in deadEnds)
                    {
                        blocked[deadEnd] = false;
                    }

                    deadEnds.Clear();
                }
                else
                {
                    deadEnds.Add(index);
                }

                path.RemoveAt(path.Count - 1);
                next[index] = 0;
                continue;
            }

            DagVariable neighbor;
            if (path[^1] == lastNeighbor)
            {
                neighbor = second;
                next[index] = parents.Count + children.Count;
            }
            else
            {
                neighbor = position < parents.Count ? parents[position] : children[position - parents.Count];
            }

            if (neighbor == second)
            {
                yield return [.. path, second];
                successfulDepth = path.Count;
                limit--;
            }
            else if (!blocked[neighbor.Index])
            {
                blocked[neighbor.Index] = true;
                path.Add(neighbor);
            }
        }
    }
}
