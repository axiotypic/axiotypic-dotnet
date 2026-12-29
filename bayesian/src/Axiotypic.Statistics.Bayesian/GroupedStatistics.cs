// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One statistic evaluated on each group of the same predictive check.</summary>
public sealed class GroupedStatistics
{
    private readonly Dictionary<string, PredictiveStatistic> _statistics;

    internal GroupedStatistics(IReadOnlyList<string> names, Dictionary<string, PredictiveStatistic> statistics)
        => (Names, _statistics) = (names, statistics);

    /// <summary>Gets the group names in first-appearance order.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>Gets the statistic for a group with at least one observed row.</summary>
    public PredictiveStatistic this[string name] => _statistics.TryGetValue(name, out var statistic)
        ? statistic : throw new ArgumentException($"Group '{name}' has no observations.", nameof(name));

    /// <summary>Combines two observed statistics and applies the same contrast within each joint draw.</summary>
    public PredictiveStatistic Contrast(string first, string second, Func<double, double, double> contrast,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        cancellationToken.ThrowIfCancellationRequested();
        var left = this[first];
        var right = this[second];
        return new PredictiveStatistic(left.Check, [first, second], contrast(left.Observed, right.Observed),
            (chain, draw) => contrast(left.Replicated.Row(chain, draw)[0], right.Replicated.Row(chain, draw)[0]),
            cancellationToken);
    }
}
