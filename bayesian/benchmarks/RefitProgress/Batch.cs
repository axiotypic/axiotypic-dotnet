// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian.Benchmarks;

internal sealed class Batch
{
    private static readonly SamplingCheckOptions Limits = new(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);
    private static readonly string[] Selected = ["c", "a", "d", "b"];
    private readonly PredictiveScore _score;
    private readonly NutsOptions _options;
    private readonly Posterior? _full;
    private readonly InfluenceTarget? _target;

    internal Batch(bool influence)
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        if (influence)
        {
            var observations = new ObservationTarget("y", ["a", "b", "c", "d"], "measurement", "common mean");
            model.Observe("y", new Normal(mu, 1), [1.0, 1, 2, 3]);
            model.IdentifyObservations(observations);
            _options = new NutsOptions(7150) { Chains = 2, Warmup = 100, Draws = 100 };
            _full = model.Sample(_options with { Seed = 71 });
            _target = new InfluenceTarget(observations, "mu", "mean measurement");
            _score = model.LogLikelihood(_full, "y").Loo();
            Schedule = Selected.Select(key => Slot(observations.RowKeys.ToList().IndexOf(key))).ToArray();
        }
        else
        {
            // RefitTests.Warnings skips position 1. The negative key is a group, not a row number.
            _options = new NutsOptions(100) { Chains = 2, Warmup = 75, Draws = 60 };
            var fit = model.Sample(new NutsOptions(41) { Chains = 1, Warmup = 10, Draws = 2 });
            var terms = new ReadOnlyTensorSpan<double>([-1, -2, -3, -4, -5, -2, -2, -4, -5, -6], [1, 2, 5]);
            _score = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Density, terms,
                [0, 1, 2, 3, 4, 5], groups: [31, 6, -8, 77, -8, 2]).Loo();
            Schedule = Enumerable.Range(0, _score.Pointwise.Count).Where(i => _score.Pointwise[i].HasWarning)
                .Select(Slot).ToArray();
        }

        UnitState Slot(int i) => new(_score.Pointwise[i].Unit, _options.Seed + (ulong)i);
    }

    internal UnitState[] Schedule { get; }
    internal string Name => _full is null ? "flagged" : "influence";

    internal Outcome Run(int workers, Action<RefitProgress>? progress, CancellationToken token,
        bool fail = false, Action? beforeBuild = null)
    {
        return _full is null
            ? new Outcome(_score.RefitFlagged(_options, Build, workers, Limits, progress, token), null)
            : new Outcome(null, _score.Influence(_full, _target!, Selected, _options, Build,
                workers, Limits, progress, token));

        RefitModel Build(RefitSplit split)
        {
            beforeBuild?.Invoke();
            var model = new Model();
            var mu = model.Parameter("mu", new Normal(0, 1));
            if (fail && split.Original.Unit == Schedule[1].Unit)
            {
                // No initial position has a finite log density.
                model.AddLogDensity(Functions.Log(-1 - mu * mu));
            }

            var law = new Normal(mu, 1);
            return split.Prepare(model, law, law);
        }
    }
}

internal sealed record Outcome(RefitReport? Refits, InfluenceReport? Influence)
{
    internal void Verify(UnitState[] schedule, Outcome? reference = null, Latest? latest = null,
        bool failed = false, bool canceled = false)
    {
        var results = Refits?.Attempts ?? Influence!.Rows.Select(r => r.Attempt).ToArray();
        var states = latest?.Read();
        var finished = results.Count(a => a.Status != RefitStatus.NotStarted);
        var successes = results.Count(a => a.Status == RefitStatus.Succeeded);
        Check(results.Count == schedule.Length && schedule.Length == 4);
        Check((Refits?.IsComplete ?? Influence!.IsComplete) == (successes == results.Count));
        Check(results.Any(a => a.Status == RefitStatus.Canceled) == canceled);
        Check(results.Count(a => a.Status == RefitStatus.Failed) == (failed ? 1 : 0));
        if (Refits is { } report)
        {
            Check(report.Completed == finished && report.Score.ExactRefitCount == successes);
            Check(report.Score.WarningCount == results.Count - successes);
            if (reference is not null && !canceled)
            {
                var expected = reference.Refits!.Score;
                Check(report.Score.Pointwise.SequenceEqual(expected.Pointwise));
                Check(report.Score.Elpd == expected.Elpd && report.Score.StandardError == expected.StandardError);
            }
        }
        else if (reference is not null)
        {
            Check(Influence!.Full == reference.Influence!.Full);
        }

        for (var i = 0; i < results.Count; i++)
        {
            var attempt = results[i];
            var unit = attempt.Original.Unit;
            var success = attempt.Status == RefitStatus.Succeeded;
            Check(unit == schedule[i].Unit && attempt.Options.Seed == schedule[i].Seed);
            Check(attempt.Options.MaxDegreeOfParallelism == 1 && attempt.Streams.Seed == attempt.Options.Seed);
            Check(success || (failed && i == 1 && attempt.Status == RefitStatus.Failed && attempt.Failure is not null)
                || (canceled && (attempt.Status == RefitStatus.NotStarted ||
                    (attempt.Status == RefitStatus.Canceled && attempt.Failure is OperationCanceledException))));
            if (success)
            {
                Check(attempt.Check?.Passed == true && attempt.Failure is null);
            }

            if (Refits is not null)
            {
                var row = Refits.Score.Pointwise.Single(r => r.Unit == unit);
                Check(success ? row.IsExactRefit && row.Elpd == attempt.Elpd
                    : row == attempt.Original && attempt.Elpd is null);
            }
            else
            {
                var row = Influence!.Rows[i];
                Check(attempt.Elpd is null && row.RowKey == Influence.Target.Observations.RowKeys[unit]);
                Check(success ? row.Omitted is not null && row.Change == row.Omitted.Mean - Influence.Full.Mean
                    : row.Omitted is null && row.Change is null);
            }

            if (reference is not null && (!canceled || success))
            {
                var other = reference.Refits?.Attempts[i] ?? reference.Influence!.Rows[i].Attempt;
                Check(attempt.Original == other.Original && attempt.Options == other.Options);
                Check(attempt.Streams == other.Streams);
                Check(attempt.Status == other.Status && attempt.Elpd == other.Elpd);
                Check(attempt.Check?.Passed == other.Check?.Passed);
                Check(attempt.Failure?.GetType() == other.Failure?.GetType());
                Check(attempt.Failure?.Message == other.Failure?.Message);
                Check(Influence?.Rows[i].Omitted == reference.Influence?.Rows[i].Omitted &&
                    Influence?.Rows[i].Change == reference.Influence?.Rows[i].Change);
            }

            if (states is not null)
            {
                Check(states[i] == (schedule[i] with { Status = attempt.Status }));
            }
        }

        if (states is not null)
        {
            Check(states.Count(s => s.Finished) == finished);
        }
    }

    internal static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (!condition)
        {
            throw new InvalidOperationException(expression);
        }
    }
}
