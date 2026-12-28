// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Two contributions for the same held-out rows, in each score's own unit numbering.</summary>
public sealed class PairedScore
{
    private PairedScore(IReadOnlyList<string> rowKeys, PointwiseScore reference, PointwiseScore candidate, double difference)
    {
        RowKeys = rowKeys;
        Reference = reference;
        Candidate = candidate;
        ElpdDifference = difference;
    }

    /// <summary>Gets the keys of the rows held out together, in observation order.</summary>
    public IReadOnlyList<string> RowKeys { get; }
    /// <summary>Gets the reference contribution, local unit key, diagnostics and refit status.</summary>
    public PointwiseScore Reference { get; }
    /// <summary>Gets the candidate contribution, local unit key, diagnostics and refit status.</summary>
    public PointwiseScore Candidate { get; }
    /// <summary>Gets candidate minus reference ELPD for this unit.</summary>
    public double ElpdDifference { get; }

    internal static IReadOnlyList<PairedScore> Create(ObservationTarget target, PredictiveScore reference,
        PredictiveScore candidate, double[] differences)
    {
        // Partition numbers follow first appearance on both sides. The display keys need not agree.
        var pairs = new PairedScore[differences.Length];
        List<string>[]? keys = null;
        if (reference.Target.Groups is { } groups)
        {
            keys = new List<string>[pairs.Length];
            for (var i = 0; i < groups.Length; i++)
            {
                (keys[groups[i]] ??= []).Add(target.RowKeys[i]);
            }
        }

        for (var i = 0; i < pairs.Length; i++)
        {
            IReadOnlyList<string> members = keys is null ? [target.RowKeys[i]] : keys[i].AsReadOnly();
            pairs[i] = new PairedScore(members, reference.Pointwise[i], candidate.Pointwise[i], differences[i]);
        }

        return Array.AsReadOnly(pairs);
    }
}
