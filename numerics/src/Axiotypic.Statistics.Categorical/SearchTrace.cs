// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A reproducible search path or branching search. Inference after selection is exploratory.</summary>
public sealed class SearchTrace
{
    internal SearchTrace(TableFit? start, IEnumerable<TableFit> models, List<SearchMove> moves, string reason, bool complete,
        int visits, int fits, long bytes)
    {
        Start = start;
        Models = models.ToImmutableArray();
        Moves = moves.ToImmutableArray();
        StoppingReason = reason;
        Complete = complete;
        Visits = visits;
        Fits = fits;
        CacheBytes = bytes;
    }

    /// <summary>Gets the initial fit, or null if it was ineligible.</summary>
    public TableFit? Start { get; }

    /// <summary>Gets the last model of a path or the minimal adequate models found so far. Empty if none qualified.</summary>
    public IReadOnlyList<TableFit> Models { get; }

    /// <summary>Gets all attempted moves, including rejections, in visit order.</summary>
    public IReadOnlyList<SearchMove> Moves { get; }

    /// <summary>Gets the reason for stopping.</summary>
    public string StoppingReason { get; }

    /// <summary>Gets whether the search finished without truncation, cycles or unresolved comparisons.</summary>
    public bool Complete { get; }

    /// <summary>Gets the number of visits charged to the budget.</summary>
    public int Visits { get; }

    /// <summary>Gets the number of actual fits attempted, excluding cache hits.</summary>
    public int Fits { get; }

    /// <summary>Gets the sum of estimated workspaces charged to the cache.</summary>
    public long CacheBytes { get; }

    /// <summary>Gets a reminder that tests on selected models are exploratory.</summary>
    public bool Exploratory { get; } = true;
}
