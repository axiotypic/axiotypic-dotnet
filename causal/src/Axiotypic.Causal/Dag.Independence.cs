// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed partial class Dag
{
    /// <summary>
    /// Lists up to <paramref name="maxResults"/> pairs of observed variables that some set of observed variables separates,
    /// each with one smallest such set. The graph implies that the pair is independent given that set.
    /// </summary>
    /// <remarks>
    /// The pairs are in declaration order. If several sets are smallest, the statement has the first in declaration order, so
    /// a set with an earlier variable precedes one without it. Linear passes per first endpoint identify partners that
    /// are independent without conditioning and those joined by a path with no collider and only latent internal variables.
    /// Other pairs can take quadratic time each in the size of the graph. The search checks for one pair beyond the
    /// limit without minimizing its set. A limit of zero tests whether there is any statement.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative.</exception>
    public IndependenceReport FindImpliedIndependencies(int maxResults) =>
        FindImpliedIndependencies(maxResults, CancellationToken.None);

    /// <inheritdoc cref="FindImpliedIndependencies(int)"/>
    /// <exception cref="OperationCanceledException">
    /// The caller canceled the search, including the check for one more pair. No partial list is returned.
    /// </exception>
    public IndependenceReport FindImpliedIndependencies(int maxResults, CancellationToken cancellationToken) =>
        FindImpliedIndependencies(maxResults, null, cancellationToken);

    internal IndependenceReport FindImpliedIndependencies(int maxResults, Action<DagVariable>? expanding,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxResults);
        cancellationToken.ThrowIfCancellationRequested();
        DagVariable[] observed = [.. Variables.Where(variable => !variable.IsLatent)];
        List<IndependenceStatement> statements = [];

        // The search keeps a network of the whole graph. Make it only when a pair needs it.
        SeparatorSearch? search = null;
        var connected = new bool[Variables.Count];

        // An arrow, or a path with only latent noncolliders inside it, stays open under any observed conditioning set.
        // Use the first endpoint as the mark so that we need not clear the array between searches.
        var joinedTo = new DagVariable?[Variables.Count];
        List<DagVariable> latent = [];
        for (var i = 0; i + 1 < observed.Length; i++)
        {
            var first = observed[i];

            // Go up to latent ancestors before going down. Going back up from a child would cross a collider.
            latent.Clear();
            Mark(Parents(first), first);
            for (var j = 0; j < latent.Count; j++)
            {
                Mark(Parents(latent[j]), first);
            }

            Mark(Children(first), first);
            for (var j = 0; j < latent.Count; j++)
            {
                Mark(Children(latent[j]), first);
            }

            var markedConnections = false;
            foreach (var second in observed.AsSpan(i + 1))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (joinedTo[second.Index] == first)
                {
                    continue;
                }

                // With nothing conditioned on, an open path can only go up and then down, possibly
                // just one way. One pass in each direction finds every such partner of first.
                if (!markedConnections)
                {
                    Array.Clear(connected);
                    connected[first.Index] = true;
                    MarkAncestors(connected, cancellationToken);
                    MarkDescendants(connected, cancellationToken);
                    markedConnections = true;
                }

                SeparatorSearch? pair = null;
                if (connected[second.Index])
                {
                    pair = search ??= new(this, expanding, cancellationToken);
                    if (!pair.CanSeparate(first, second))
                    {
                        continue;
                    }
                }

                // The pair beyond the limit needs no set. Finding the smallest one can take far longer than this check.
                if (statements.Count == maxResults)
                {
                    return new([.. statements], false);
                }

                statements.Add(new(first, second, pair?.FindSmallest() ?? []));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new([.. statements], true);

        void Mark(IReadOnlyList<DagVariable> neighbors, DagVariable first)
        {
            for (var i = 0; i < neighbors.Count; i++)
            {
                if ((i & 255) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var neighbor = neighbors[i];
                if (neighbor.IsLatent && joinedTo[neighbor.Index] != first)
                {
                    latent.Add(neighbor);
                }

                joinedTo[neighbor.Index] = first;
            }
        }
    }
}
