// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Reports the latest counts for one call to <see cref="Shap"/>.</summary>
/// <remarks>
/// Set <see cref="ShapLimits.Progress"/> before the call. Use a fresh monitor for each explanation.
/// The monitor keeps no rows, predictions or contributions. A failed or canceled call leaves the last counts available.
/// </remarks>
public sealed class ShapProgress
{
    private readonly Lock _gate = new();
    private long _completedBatches;
    private long? _totalBatches;
    private long _completedPairs;
    private long? _totalPairs;

    /// <summary>Reads the latest counts from any thread, for example on each tick of a display timer.</summary>
    /// <returns>A consistent snapshot across all workers and queries, with null totals until validation succeeds.</returns>
    /// <remarks>
    /// A reader can skip updates. Wait for the explanation to return before treating it as successful.
    /// Even after the last prediction, the call can still fail or be canceled while computing contributions.
    /// </remarks>
    public ShapSnapshot Read()
    {
        lock (_gate)
        {
            return new ShapSnapshot(_completedBatches, _totalBatches, _completedPairs, _totalPairs);
        }
    }

    internal void Begin(long batches, long pairs)
    {
        lock (_gate)
        {
            if (_totalBatches.HasValue)
            {
                throw new InvalidOperationException("A progress monitor belongs to a single explanation.");
            }

            _totalBatches = batches;
            _totalPairs = pairs;
        }
    }

    internal void CompleteBatch()
    {
        lock (_gate)
        {
            _completedBatches++;
        }
    }

    internal void CompletePairs(int count)
    {
        lock (_gate)
        {
            _completedPairs += count;
        }
    }
}
