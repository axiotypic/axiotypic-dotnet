#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
#:include Cases.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

if (args is not ([_, _] or [_, _, "smoke"]) ||
    args[0] is not ("control" or "check" or "trace" or "both" or "count" or "count-check"))
{
    throw new ArgumentException("Usage: Preparation.cs control|check|trace|both|count|count-check directory [smoke]");
}

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
var variant = args[0];
var directory = Directory.CreateDirectory(args[1]).FullName;
var rounds = args.Length == 3 ? 1 : 9;
var counted = variant is "count" or "count-check";
var probe = variant is "control" or "check" ? null : new Probe();
using var output = File.CreateText(Path.Combine(directory, $"{variant}.csv"));
output.WriteLine(probe is null ? "case,workers,live,round,us,bytes" :
    "case,point,round,exitUs,catchUs,fit,score,shuffle,keys,arrays,comparisons");
using var live = new CancellationTokenSource();

foreach (var (name, n, width) in new[] { ("single", 65_536, 65_536), ("blocks", 65_536, 256),
    ("pairs", 65_536, 2), ("large", 262_144, 2), ("exact", 6, 2), ("score", 65_536, 2) })
{
    var (x, y, _) = Batch.Data(n);
    var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
    var poisson = name == "score";
    var spec = poisson ? new RegressionSpec(design, Response.Poisson(y), Link.Log) :
        new RegressionSpec(design, Response.Gaussian(Array.ConvertAll(y, value => (double)value)), Link.Identity);
    var fit = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
    var blocks = Enumerable.Range(0, n).Select(i => i / width).ToArray();
    foreach (var residuals in poisson ? new[] { false } : new[] { false, true })
    {
        var scheme = residuals ? PermutationScheme.FreedmanLane : PermutationScheme.ExchangeableResponses;
        var label = residuals ? $"{name}-residual" : name;
        var path = Path.Combine(directory, $"{label}.json");
        var expected = variant == "control" && !File.Exists(path) ? null : File.ReadAllBytes(path);

        if (probe is null)
        {
            for (var round = -3; round < rounds; round++)
            {
                foreach (var workers in round % 2 == 0 ? new[] { 1, 2 } : new[] { 2, 1 })
                {
                    foreach (var useToken in round % 2 == 0 ? new[] { false, true } : new[] { true, false })
                    {
                        var token = useToken ? live.Token : CancellationToken.None;
                        var before = GC.GetTotalAllocatedBytes(precise: true);
                        var start = Stopwatch.GetTimestamp();
                        var result = Run(workers, token);
                        var elapsed = Stopwatch.GetElapsedTime(start);
                        var bytes = GC.GetTotalAllocatedBytes(precise: true) - before;
                        Verify(result);
                        if (round >= 0)
                        {
                            output.WriteLine($"{label},{workers},{useToken},{round},{elapsed.TotalMicroseconds:F3},{bytes}");
                        }
                    }
                }
            }
        }
        else
        {
            // Confirm the markers on a complete call before interpreting their absence on a stop.
            probe.Begin();
            Verify(Run(1, live.Token));
            probe.Complete(poisson);
            for (var round = counted ? 0 : -3; round < (counted ? 1 : rounds); round++)
            {
                foreach (var point in residuals ? new[] { "group", "copy" } : new[] { "group", "copy", "validate" })
                {
                    using var stop = new CancellationTokenSource();
                    probe.Begin(point, stop);
                    try
                    {
                        Run(1, stop.Token);
                        throw new InvalidOperationException($"Returned a result for {label} after a stop at {point}.");
                    }
                    catch (OperationCanceledException error) when (stop.IsCancellationRequested && error.CancellationToken == stop.Token)
                    {
                        var end = Stopwatch.GetTimestamp();
                        var row = probe.Stop(end, counted, variant is "both" or "count-check", n, n / width, residuals, poisson);
                        if (round >= 0)
                        {
                            output.WriteLine($"{label},{point},{round},{row}");
                        }
                    }
                }
            }
        }

        RegressionPermutationTest Run(int workers, CancellationToken token) =>
            RegressionPermutationTest.Compare(fit, spec, 8, 17, blocks, scheme, workers, token);

        void Verify(RegressionPermutationTest result)
        {
            var snapshot = Batch.Snapshot(result);
            if (expected is null)
            {
                File.WriteAllBytes(path, snapshot);
                expected = snapshot;
            }

            if (result.IsExact != (name == "exact") || result.Statistics.Count != 8 ||
                !expected.AsSpan().SequenceEqual(snapshot))
            {
                throw new InvalidOperationException($"Different statistics, failures or bounds for {label}.");
            }
        }
    }
}

Console.WriteLine($"{variant} verified");

internal sealed class Probe
{
    private readonly int[] _counts = new int[3];
    private readonly int[] _before = new int[3];
    private string? _point;
    private CancellationTokenSource? _stop;
    private long _request;
    private long _exit;
    private int _fit;
    private int _score;
    private int _shuffle;

    internal Probe()
    {
        AppContext.SetData("Preparation.Mark", (Action<string>)Mark);
        AppContext.SetData("Preparation.Counts", _counts);
    }

    internal void Begin(string? point = null, CancellationTokenSource? stop = null)
    {
        Array.Clear(_counts);
        _point = point;
        _stop = stop;
        _request = _exit = _fit = _score = _shuffle = 0;
    }

    private void Mark(string phase)
    {
        switch (phase)
        {
            case "exit": _exit = Stopwatch.GetTimestamp(); break;
            case "fit": _fit++; break;
            case "score": _score++; break;
            case "shuffle": _shuffle++; break;
        }

        if (phase == _point)
        {
            _counts.CopyTo(_before, 0);
            _request = Stopwatch.GetTimestamp();
            _stop!.Cancel();
        }
    }

    internal void Complete(bool poisson)
    {
        if (_exit == 0 || _fit != (poisson ? 0 : 1) || _score != (poisson ? 1 : 0) || _shuffle != 8)
        {
            throw new InvalidOperationException("Missing fit, score or shuffle markers.");
        }
    }

    internal string Stop(long end, bool counted, bool check, int rows, int groups, bool residuals, bool poisson)
    {
        if (_request == 0 || _exit < _request || _exit > end || _shuffle != 0 ||
            _fit != (!check && !poisson ? 1 : 0) || _score != (!check && poisson ? 1 : 0))
        {
            throw new InvalidOperationException($"Unexpected sequence after {_point}.");
        }

        var next = $"{_fit},{_score},{_shuffle}";
        if (!counted)
        {
            return $"{Wait(_exit):F3},{Wait(end):F3},{next},,,";
        }

        var keys = _counts[0] - _before[0];
        var copies = _counts[1] - _before[1];
        var comparisons = _counts[2] - _before[2];
        var afterFirst = (check ? Math.Min(256, rows) : rows) - 1;
        var validations = residuals ? 0 : rows;
        var expected = _point switch
        {
            "group" when check => (afterFirst, 0, 0),
            "group" => (afterFirst, groups, validations),
            "copy" when check => (0, 1, 0),
            "copy" => (0, groups, validations),
            "validate" => (0, 0, afterFirst),
            _ => throw new InvalidOperationException(),
        };
        if ((keys, copies, comparisons) != expected)
        {
            throw new InvalidOperationException($"Unexpected work after {_point}: {keys}, {copies}, {comparisons}.");
        }

        return $",,{next},{keys},{copies},{comparisons}";

        double Wait(long stamp) => Stopwatch.GetElapsedTime(_request, stamp).TotalMicroseconds;
    }
}
