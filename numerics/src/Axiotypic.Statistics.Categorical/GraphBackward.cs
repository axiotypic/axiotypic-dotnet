// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Backward edge searches on graphical models (Christensen, §6.5, https://doi.org/10.1007/978-3-031-69038-9).</summary>
/// <remarks>Each pass tests every remaining edge that the method allows, even if an earlier pass kept it. The probability
/// of the same deletion can rise once another edge is gone. Deleting an edge removes every term that contains the pair.</remarks>
public static class GraphBackward
{
    /// <summary>Deletes edges one at a time, considering only deletions that leave a decomposable model.</summary>
    /// <remarks>These are the edges that belong to a single clique.</remarks>
    /// <exception cref="ArgumentException">The largest model is not decomposable or the controls are invalid.</exception>
    public static SearchTrace Wermuth(CandidateSet candidates, SelectionOptions? options = null,
        CancellationToken cancellationToken = default) => Search(candidates, options, SearchMethod.Wermuth, cancellationToken);

    /// <summary>Deletes edges one at a time, considering every remaining edge, including those shared by cliques.</summary>
    /// <remarks>The selected model is graphical but need not be decomposable.</remarks>
    /// <exception cref="ArgumentException">The largest model is not graphical or the controls are invalid.</exception>
    public static SearchTrace EdwardsKreiner(CandidateSet candidates, SelectionOptions? options = null,
        CancellationToken cancellationToken = default) => Search(candidates, options, SearchMethod.EdwardsKreiner, cancellationToken);

    private static SearchTrace Search(CandidateSet candidates, SelectionOptions? options, SearchMethod method, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        token.ThrowIfCancellationRequested();
        var graph = ModelGraph.Analyze(candidates.Largest);
        if (!graph.IsGraphical || (method == SearchMethod.Wermuth && !graph.IsChordal))
            throw new ArgumentException("The largest model is outside the requested graph family.", nameof(candidates));
        return Selection.Path(candidates, candidates.Full, SearchDirection.Backward, options ?? new(), method, token);
    }
}
