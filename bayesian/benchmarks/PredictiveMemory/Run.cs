#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

var entered = DateTime.UtcNow;
var reduced = args switch
{
    [] => false,
    ["--reduced"] => true,
    _ => throw new ArgumentException("Run with no arguments or --reduced.", nameof(args)),
};
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
using var process = Process.GetCurrentProcess();
Console.WriteLine($"Process to entry (ms) {(entered - process.StartTime.ToUniversalTime()).TotalMilliseconds:F1}");
Console.WriteLine(string.Join(',', "rows", "draws", "first_ms", "median_ms", "peak_bytes",
    "spread_sum", "gap_sum", "spread_high", "gap_high", "gap_low"));
foreach (var rows in new[] { 20, 500, 5000 })
{
    foreach (var draws in new[] { 1000, 8000 })
    {
        var work = new Workload(rows, draws, reduced);
        var first = work.Time(out var reference);
        var times = new double[3];
        for (var i = 0; i < times.Length; i++)
        {
            times[i] = work.Time(out var replay);
            Workload.Compare(reference, replay);
        }

        Array.Sort(times);
        var bytes = Enumerable.Range(0, 3).Max(_ => work.Peak(reference));
        if (reduced)
        {
            // Keep the full reference out of the timed and live-memory measurements.
            var full = new Workload(rows, draws, false);
            full.Time(out var materialized);
            Workload.Compare(materialized, reference);
        }

        var spread = reference[0];
        var gap = reference[3];
        Console.WriteLine($"{rows},{draws},{first:F2},{times[1]:F2},{bytes},{spread.Values.Sum()},{gap.Values.Sum()}," +
            $"{spread.High},{gap.High},{gap.Low}");
    }
}

internal sealed record Snapshot(double Observed, double[] Values, double High, double Low, double Above, double Below);

internal sealed class Workload
{
    private readonly CompiledModel _model;
    private readonly PredictionGroups _groups;
    private readonly PriorDraws _prior;
    private readonly bool _reduced;
    private bool _probe;
    private long _peak;
    private int _calls;
    private int _groupCalls;

    internal Workload(int rows, int draws, bool reduced)
    {
        _reduced = reduced;
        // Repeat the original assignment in samples/Workflow/Batches.csv, with distinct batch keys.
        int[] day = [1, 1, 2, 2, 2, 3, 3, 4, 5, 5, 5, 5, 6, 7, 7, 8, 8, 8, 9, 9];
        var keys = Enumerable.Range(0, rows).Select(i => $"batch-{i}").ToArray();
        var labels = Enumerable.Range(0, rows).Select(i => i % day.Length < 10 ? "A" : "B").ToArray();
        var counts = Enumerable.Range(0, rows).Select(i => day[i % day.Length]).ToArray();
        var model = new Model();
        var p = model.Parameter("p", new Beta(2, 2));
        model.Observe("y", new Binomial(p), Response.Binomial(counts, 10));
        model.IdentifyObservations(new ObservationTarget("y", keys, "successes", "known process"));
        _groups = new PredictionGroups(keys, labels);
        _model = model.Compile();
        _prior = _model.SamplePrior(draws, 10);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal double Time(out Snapshot[] snapshots)
    {
        var start = Stopwatch.GetTimestamp();
        var results = Run();
        var elapsed = Stopwatch.GetElapsedTime(start);
        snapshots = Capture(results);
        return elapsed.TotalMilliseconds;
    }

    internal long Peak(Snapshot[] reference)
    {
        // The model, draws, row map and small replay reference are live on both sides.
        _probe = true;
        _peak = 0;
        _calls = 0;
        _groupCalls = 0;
        var baseline = GC.GetTotalMemory(true);
        var results = Run();
        ObserveHeap();
        Compare(reference, Capture(results));
        GC.KeepAlive(results);
        GC.KeepAlive(this);
        return _peak - baseline;
    }

    private PredictiveStatistic[] Run()
    {
        PredictiveStatistic spread;
        GroupedStatistics totals;
        if (_reduced)
        {
            var results = _model.CheckStatistics(_prior, "y", 11, Spread, _groups, Total);
            spread = results.Pooled;
            totals = results.Grouped;
        }
        else
        {
            var check = _model.CheckPredictions(_prior, "y", 11, _groups);
            spread = check.Statistic(Spread);
            totals = check.ByGroup(Total);
        }

        var gap = totals.Contrast("B", "A", (b, a) => Math.Abs(b - a));
        return [spread, totals["A"], totals["B"], gap];
    }

    private void ObserveHeap() => _peak = Math.Max(_peak, GC.GetTotalMemory(true));

    private double Spread(ReadOnlySpan<double> values)
    {
        if (_probe && ++_calls == _prior.Draws + 1)
        {
            ObserveHeap();
        }

        double sum = 0, squares = 0;
        foreach (var x in values)
        {
            sum += x;
            squares += x * x;
        }

        return values.Length * squares - sum * sum;
    }

    private double Total(ReadOnlySpan<double> values)
    {
        if (_probe && ++_groupCalls == 2 * (_prior.Draws + 1))
        {
            ObserveHeap();
        }

        double sum = 0;
        foreach (var x in values)
        {
            sum += x;
        }

        return sum;
    }

    private static Snapshot[] Capture(PredictiveStatistic[] results) => Array.ConvertAll(results,
        s => new Snapshot(s.Observed, s.Replicated.Draws(), s.AtLeastObserved, s.AtMostObserved,
            s.AboveObserved, s.BelowObserved));

    internal static void Compare(Snapshot[] reference, Snapshot[] replay)
    {
        for (var i = 0; i < reference.Length; i++)
        {
            var expected = reference[i];
            var actual = replay[i];
            if (!expected.Values.AsSpan().SequenceEqual(actual.Values) || expected.Observed != actual.Observed ||
                expected.High != actual.High || expected.Low != actual.Low ||
                expected.Above != actual.Above || expected.Below != actual.Below)
            {
                throw new InvalidOperationException($"Statistic {i} did not replay.");
            }
        }
    }
}
