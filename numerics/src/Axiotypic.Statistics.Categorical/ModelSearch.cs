// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

// One cache per experiment and set of solver controls. Only regular models enter comparisons.
internal sealed class ModelSearch(CandidateSet candidates, SelectionOptions options, SearchMethod method, CancellationToken token)
{
    private readonly Dictionary<BigInteger, TableFit> _cache = [];
    private long _bytes;
    private int _visits;
    private int _fits;
    private bool _unresolved;

    internal CandidateSet Candidates => candidates;
    internal SelectionOptions Options => options;
    internal SearchMethod Method => method;
    internal IReadOnlyDictionary<int, double>? Cutoffs { get; init; }
    internal SearchDirection? StepwiseDirection { get; init; }
    internal LogLinearSpec StartSpec { get; private set; } = candidates.Largest;
    internal TableFit? Start { get; private set; }
    internal double? Dispersion { get; set; }
    internal List<SearchMove> Moves { get; } = [];
    internal string? Stop { get; set; }

    internal TableFit? Begin(BigInteger mask)
    {
        Charge();
        StartSpec = candidates.Spec(mask);
        Start = Fit(mask, StartSpec, out var reason);
        if (Start is null)
            Stop = reason;
        return Start;
    }

    internal bool Charge()
    {
        token.ThrowIfCancellationRequested();
        if (_visits == options.MaxCandidates)
        {
            Stop = $"The search needs at least {_visits + 1L} visits, exceeding {options.MaxCandidates}.";
            return false;
        }

        _visits++;
        return true;
    }

    internal TableFit? Fit(BigInteger mask, out string reason)
    {
        reason = "";
        if (_cache.TryGetValue(mask, out var cached))
            return cached;
        return Fit(mask, candidates.Spec(mask), out reason);
    }

    private TableFit? Fit(BigInteger mask, LogLinearSpec spec, out string reason)
    {
        reason = "";
        var bytes = TableWorkspace.Estimate(spec);
        if (bytes is null || bytes > options.MaxCacheBytes - _bytes)
        {
            reason = Stop = $"Cannot cache a fit requiring {bytes} bytes with {_bytes} of {options.MaxCacheBytes} used.";
            return null;
        }

        _fits++;
        var result = LogLinear.Fit(spec, options.FitOptions, token);
        if (result is TableFitResult.Regular regular)
        {
            _cache.Add(mask, regular.Fit);
            _bytes += bytes.Value;
            return regular.Fit;
        }

        _unresolved = true;
        reason = result is TableFitResult.Failure failure ? Selection.FailureMessage(failure)
            : "A boundary fit has no regular comparison.";
        return null;
    }

    internal ChiSquaredTestResult? Compare(TableFit smaller, TableFit larger, out string reason)
    {
        reason = "";
        if (smaller.Rank == larger.Rank)
        {
            reason = "Aliased change with zero degrees of freedom.";
            return null;
        }

        try
        {
            return TableComparison.Nested(smaller, larger, options.Statistic);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            _unresolved = true;
            reason = error.Message;
            return null;
        }
    }

    internal SearchTrace Finish(IEnumerable<TableFit> models) =>
        new(this, models, Stop ?? (_unresolved ? "Some comparisons were unavailable." : "No further eligible move."),
            Stop is null && !_unresolved, _visits, _fits, _bytes);
}
