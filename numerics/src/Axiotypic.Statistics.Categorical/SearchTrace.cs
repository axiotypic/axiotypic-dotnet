// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A reproducible search path or branching search. Inference after selection is exploratory.</summary>
public sealed class SearchTrace
{
    internal SearchTrace(ModelSearch search, IEnumerable<TableFit> models, string reason, bool complete,
        int visits, int fits, long bytes)
    {
        Candidates = search.Candidates;
        Options = search.Options;
        Method = search.Method;
        Cutoffs = search.Cutoffs;
        StepwiseDirection = search.StepwiseDirection;
        StartSpec = search.StartSpec;
        Start = search.Start;
        Dispersion = search.Dispersion;
        Models = models.ToImmutableArray();
        Moves = search.Moves.ToImmutableArray();
        StoppingReason = reason;
        Complete = complete;
        Visits = visits;
        Fits = fits;
        CacheBytes = bytes;
    }

    /// <summary>Gets the immutable family, including the experiment, required terms and term order.</summary>
    public CandidateSet Candidates { get; }

    /// <summary>Gets the immutable controls used for the search, including defaults and budgets.</summary>
    public SelectionOptions Options { get; }

    /// <summary>Gets the procedure that ran.</summary>
    public SearchMethod Method { get; }

    /// <summary>Gets the deviance ceiling used for each optional order by <see cref="Selection.Aitkin"/>, or null for another
    /// method.</summary>
    public IReadOnlyDictionary<int, double>? Cutoffs { get; }

    /// <summary>Gets the direction for <see cref="Selection.Stepwise"/>, or null for an edge or branching search.</summary>
    public SearchDirection? StepwiseDirection { get; }

    /// <summary>Gets the initial hierarchy, even if its fit failed or exceeded the cache limit.</summary>
    public LogLinearSpec StartSpec { get; }

    /// <summary>Gets the estimated dispersion of the largest model used to compare Cₚ, or null if none was used.</summary>
    public double? Dispersion { get; }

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
