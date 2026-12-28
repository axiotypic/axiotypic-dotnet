// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Statistics retained while simulating one response, without the replicated datasets.</summary>
public sealed class ReducedPredictions
{
    private readonly PredictiveStatistic? _pooled;
    private readonly GroupedStatistics? _grouped;

    internal ReducedPredictions(PredictiveCheck check, PredictiveStatistic? pooled, GroupedStatistics? grouped)
        => (Check, _pooled, _grouped) = (check, pooled, grouped);

    /// <summary>Gets the observed response, source draws, seed and design information.</summary>
    public PredictiveCheck Check { get; }
    /// <summary>Gets the statistic over the whole response.</summary>
    /// <exception cref="InvalidOperationException">No pooled statistic was requested.</exception>
    public PredictiveStatistic Pooled => _pooled ?? throw new InvalidOperationException("No pooled statistic was requested.");
    /// <summary>Gets the statistics by group. Contrasts can still be computed from the retained draws.</summary>
    /// <exception cref="InvalidOperationException">No grouped statistic was requested.</exception>
    public GroupedStatistics Grouped => _grouped ?? throw new InvalidOperationException("No grouped statistic was requested.");
}

// The returned statistics must not keep a reference to the callbacks or their working buffers.
internal sealed class PredictionReduction
{
    private readonly double[] _observations;
    private readonly ObservationTarget? _target;
    private readonly bool _supplied;
    private readonly DataStatistic? _statistic;
    private readonly PredictionGroups? _groups;
    private readonly DataStatistic? _byGroup;
    private readonly List<(DataStatistic Evaluate, PredictiveStatistic Result)> _statistics = [];
    private ReducedPredictions? _result;

    internal PredictionReduction(string name, double[] observations, ObservationTarget? target, bool supplied,
        DataStatistic? statistic, PredictionGroups? groups, DataStatistic? byGroup)
    {
        if ((groups is null) != (byGroup is null))
        {
            throw new ArgumentException("Supply both the groups and a statistic for each group.", nameof(byGroup));
        }

        if (statistic is null && byGroup is null)
        {
            throw new ArgumentException("Request a pooled or grouped statistic.", nameof(statistic));
        }

        Name = name;
        _observations = observations;
        _target = target;
        _supplied = supplied;
        _statistic = statistic;
        _groups = groups;
        _byGroup = byGroup;
    }

    internal string Name { get; }
    internal ReducedPredictions Result => _result ?? throw new InvalidOperationException($"No simulation for '{Name}'.");

    internal void Initialize(ParameterDraws source, ulong seed, OutcomeSpec outcome, SimulationRows rows,
        CancellationToken token)
    {
        if (_supplied)
        {
            PredictiveCheck.ValidateResponse(_target!, _observations, rows, outcome.Dimension.RowLength, outcome.Length);
        }

        var check = new PredictiveCheck(Name, _observations, _target, source, seed, rows, _groups, _supplied);
        var pooled = _statistic is null ? null : Add(_statistic, []);
        GroupedStatistics? grouped = null;
        if (_groups is not null)
        {
            var results = new Dictionary<string, PredictiveStatistic>(StringComparer.Ordinal);
            foreach (var group in _groups.Names)
            {
                results.Add(group, Add(_groups.Slice(group, _byGroup!), [group]));
            }

            grouped = new GroupedStatistics(_groups.Names, results);
        }

        _result = new ReducedPredictions(check, pooled, grouped);

        PredictiveStatistic Add(DataStatistic evaluate, IReadOnlyList<string> groups)
        {
            token.ThrowIfCancellationRequested();
            var result = new PredictiveStatistic(check, groups, evaluate(_observations));
            _statistics.Add((evaluate, result));
            return result;
        }
    }

    internal void MarkExcluded(int chain, int draw)
    {
        foreach (var (_, result) in _statistics)
        {
            result.Replicated.MarkExcluded(chain, draw);
        }
    }

    internal void Store(int chain, int draw, ReadOnlySpan<double> values, CancellationToken token)
    {
        foreach (var (evaluate, result) in _statistics)
        {
            token.ThrowIfCancellationRequested();
            result.Store(chain, draw, evaluate(values));
        }

        token.ThrowIfCancellationRequested();
    }
}
