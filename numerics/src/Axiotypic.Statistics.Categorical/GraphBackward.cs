// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Backward edge searches on graphical models (Christensen, §6.5, https://doi.org/10.1007/978-3-031-69038-9).</summary>
public static class GraphBackward
{
    /// <summary>Reconsiders each remaining edge whose removal preserves decomposability.</summary>
    /// <exception cref="ArgumentException">The largest model is not decomposable or the controls are invalid.</exception>
    public static SearchTrace Wermuth(CandidateSet candidates, SelectionOptions? options = null,
        CancellationToken cancellationToken = default) => Search(candidates, options, true, cancellationToken);

    /// <summary>Reconsiders every remaining edge, including those shared by cliques.</summary>
    /// <exception cref="ArgumentException">The largest model is not graphical or the controls are invalid.</exception>
    public static SearchTrace EdwardsKreiner(CandidateSet candidates, SelectionOptions? options = null,
        CancellationToken cancellationToken = default) => Search(candidates, options, false, cancellationToken);

    private static SearchTrace Search(CandidateSet candidates, SelectionOptions? options, bool decomposable, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        token.ThrowIfCancellationRequested();
        var graph = ModelGraph.Analyze(candidates.Largest);
        if (!graph.IsGraphical || (decomposable && !graph.IsChordal))
            throw new ArgumentException("The largest model is outside the requested graph family.", nameof(candidates));
        return Selection.Path(candidates, candidates.Full, SearchDirection.Backward, options ?? new(), decomposable, token);
    }
}
