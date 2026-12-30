// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

// One cache per experiment and set of solver controls. Only regular models enter comparisons.
internal sealed class ModelSearch(CandidateSet candidates, SelectionOptions options, CancellationToken token)
{
    private readonly Dictionary<BigInteger, TableFit> _cache = [];
    private long _bytes;
    private int _visits;
    private int _fits;
    private bool _unresolved;

    internal List<SearchMove> Moves { get; } = [];
    internal string? Stop { get; set; }
    internal TableFit? Start { get; set; }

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
        var spec = candidates.Spec(mask);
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
        new(Start, models, Moves, Stop ?? (_unresolved ? "Some comparisons were unavailable." : "No further eligible move."),
            Stop is null && !_unresolved, _visits, _fits, _bytes);
}
