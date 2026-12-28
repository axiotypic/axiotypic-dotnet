// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One group label per keyed observation, in the same order as the response.</summary>
public sealed class PredictionGroups
{
    private readonly Dictionary<string, int[]> _indices;

    /// <summary>Copies unique row keys and their nonblank labels. Both use ordinal equality.</summary>
    public PredictionGroups(ReadOnlySpan<string> rowKeys, ReadOnlySpan<string> labels)
    {
        RowKeys = ObservationKeys.Copy(rowKeys);
        if (labels.Length != RowKeys.Count)
        {
            throw new ArgumentException("Supply one group label per observation key.", nameof(labels));
        }

        var snapshot = labels.ToArray();
        for (var i = 0; i < snapshot.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(snapshot[i]))
            {
                throw new ArgumentException($"Missing group label at row {i}.", nameof(labels));
            }
        }

        Labels = Array.AsReadOnly(snapshot);
        var groups = Enumerable.Range(0, snapshot.Length).GroupBy(i => snapshot[i], StringComparer.Ordinal).ToArray();
        Names = Array.AsReadOnly(Array.ConvertAll(groups, group => group.Key));
        _indices = groups.ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
    }

    /// <summary>Gets the observation keys in row order.</summary>
    public IReadOnlyList<string> RowKeys { get; }
    /// <summary>Gets the group label at each row.</summary>
    public IReadOnlyList<string> Labels { get; }
    /// <summary>Gets the distinct group names in first-appearance order.</summary>
    public IReadOnlyList<string> Names { get; }

    internal DataStatistic Slice(string group, DataStatistic statistic)
    {
        var indices = _indices[group];
        var slice = new double[indices.Length];
        return values =>
        {
            for (var i = 0; i < indices.Length; i++)
            {
                slice[i] = values[indices[i]];
            }

            return statistic(slice);
        };
    }

    internal void Validate(ObservationTarget? target, string name, string parameter)
    {
        if (target is null)
        {
            throw new InvalidOperationException($"Declare observation keys for '{name}' with IdentifyObservations before fitting.");
        }

        if (ObservationKeys.Mismatch(target.RowKeys, RowKeys) is { } mismatch)
        {
            throw new ArgumentException($"Cannot group '{name}'. {mismatch}", parameter);
        }
    }
}
