// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Reports the latest fold and search counts for one validation call.</summary>
/// <remarks>
/// Set <see cref="ValidationScores.Progress"/> before validation or selection, including repeated runs.
/// Use a fresh monitor for each call. A second run on the same monitor throws <see cref="InvalidOperationException"/>.
/// The monitor holds no input rows, predictions, scores or models. The call reports success, failure or cancellation.
/// </remarks>
public sealed class ValidationProgress
{
    private readonly Lock _gate = new();
    private long _foldCount;
    private long _completedFolds;
    private int _candidateCount;
    private bool _nested;
    private Search[] _searches = [];

    /// <summary>Returns a copy of the latest counts. Before validation starts, all counts are zero.</summary>
    /// <remarks>
    /// Read from any thread. Reads can miss updates. A failure or cancellation leaves the last counts available.
    /// Completing every fold can still leave pooled scoring or a refit to do.
    /// </remarks>
    public ValidationSnapshot Read()
    {
        lock (_gate)
        {
            return new ValidationSnapshot(_foldCount, _completedFolds, _candidateCount,
                Array.ConvertAll(_searches, static search => search.Read()));
        }
    }

    internal void Begin(int folds, int candidates = 0, bool nested = false)
    {
        lock (_gate)
        {
            if (_foldCount != 0)
            {
                throw new InvalidOperationException("A progress monitor belongs to a single validation run.");
            }

            _nested = nested;
            _candidateCount = candidates;
            _foldCount = nested || candidates == 0 ? folds : (long)folds * candidates;
            _searches = candidates == 0 ? [] : new Search[nested ? folds : 1];
        }
    }

    internal void StartCandidate(int search, int index, int folds)
    {
        lock (_gate)
        {
            _searches[search] = new Search { CandidateIndex = index, FoldCount = folds };
        }
    }

    internal void CompleteFold(int? search)
    {
        lock (_gate)
        {
            if (search is { } index)
            {
                _searches[index].CompletedFolds++;
            }

            // Inner folds advance their own search. Only outer scores count toward the outer total.
            if (!_nested || search is null)
            {
                _completedFolds++;
            }
        }
    }

    internal void StartRefit(int search)
    {
        lock (_gate)
        {
            _searches[search].RefitStarted = true;
        }
    }

    internal void CompleteRefit(int search)
    {
        lock (_gate)
        {
            _searches[search].RefitCompleted = true;
        }
    }

    // Writers only update counters. A reader copies them under the same lock, then works on its own copy.
    private struct Search
    {
        internal int? CandidateIndex;
        internal int FoldCount;
        internal int CompletedFolds;
        internal bool RefitStarted;
        internal bool RefitCompleted;

        internal readonly ValidationSearchProgress Read() =>
            new(CandidateIndex, FoldCount, CompletedFolds, RefitStarted, RefitCompleted);
    }
}
