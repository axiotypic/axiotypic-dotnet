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
    /// a set with an earlier variable precedes one without it. A pair has no statement if an arrow joins it, or if only a
    /// latent variable could separate it. The time for each pair is at most quadratic in the size of the graph. The search
    /// looks for one pair beyond the limit to tell a complete list from one that the limit cut short, so a limit of zero
    /// tests whether there is any statement.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative.</exception>
    public IndependenceReport ImpliedIndependencies(int maxResults) =>
        ImpliedIndependencies(maxResults, CancellationToken.None);

    /// <inheritdoc cref="ImpliedIndependencies(int)"/>
    /// <exception cref="OperationCanceledException">
    /// The caller canceled the search, including the check for one more pair. No partial list is returned.
    /// </exception>
    public IndependenceReport ImpliedIndependencies(int maxResults, CancellationToken cancellationToken) =>
        ImpliedIndependencies(maxResults, null, cancellationToken);

    internal IndependenceReport ImpliedIndependencies(int maxResults, Action<DagVariable>? expanding,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxResults);
        cancellationToken.ThrowIfCancellationRequested();
        SeparatorSearch search = new(this, expanding, cancellationToken);
        DagVariable[] observed = [.. Variables.Where(variable => !variable.IsLatent)];
        List<IndependenceStatement> statements = [];
        for (var i = 0; i < observed.Length; i++)
        {
            var first = observed[i];
            HashSet<DagVariable> joined = [.. Parents(first), .. Children(first)];
            foreach (var second in observed.AsSpan(i + 1))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (joined.Contains(second) || search.FindSmallest(first, second) is not { } given)
                {
                    continue;
                }

                if (statements.Count == maxResults)
                {
                    return new([.. statements], false);
                }

                statements.Add(new(first, second, given));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new([.. statements], true);
    }
}
