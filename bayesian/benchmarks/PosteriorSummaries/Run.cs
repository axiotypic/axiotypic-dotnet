#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Probe.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Benchmarks;

if (args is not ["original" or "probe", _])
{
    Console.Error.WriteLine("Usage: Run.cs (original | probe) results-directory");
    return 2;
}

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var original = args[0] == "original";
var directory = Directory.CreateDirectory(args[1]).FullName;
var probe = new Probe();
AppContext.SetData("SummaryProbe", (Action<string>)probe.Mark);
using var times = new StreamWriter(Path.Combine(directory, $"{args[0]}.csv"));
using var stops = original ? null : new StreamWriter(Path.Combine(directory, "stops.csv"));
times.WriteLine(original ? "case,trial,total,bytes" : $"case,trial,rows,phases,{Probe.Columns}");
stops?.WriteLine("case,trial,checks,request,observed,untilCheck,untilCatch,ran,skipped,untouchedRows");

var many = PosteriorDraws(256, vector: true);
var deep = PosteriorDraws(32768, vector: false);
Measure("many", many.Summary, 128);
Measure("vector", many["x"].Summaries, 64);
Measure("deep", deep.Summary, 1);
Measure("scalar", deep["x"].Summaries, 1);
var shortest = new SummaryOptions(interval: SummaryInterval.Shortest);
Measure("shortest", () => deep.Summary(shortest), 1);
Measure("weighted", Weighted(4096).Summary, 1);
Measure("largeWeighted", Weighted(131072).Summary, 1);
return 0;

static DrawSet PosteriorDraws(int draws, bool vector)
{
    var model = new Model();
    if (vector)
    {
        var dimension = new Dimension("index", 64);
        model.Parameter("x", new Normal(0, 1), dimension);
        model.Parameter("y", new Normal(0, 1), dimension);
    }
    else
    {
        model.Parameter("x", new Normal(0, 1));
    }

    return model.Sample(new NutsOptions(42)
    {
        Chains = 4,
        Warmup = 100,
        Draws = draws,
        MaxDepth = 3,
        MaxDegreeOfParallelism = 1,
    });
}

static DrawSet Weighted(int draws)
{
    var model = new Model();
    model.Parameter("x", new Normal(0, 1));
    return model.SamplePrior(draws, 42).Reweight(draw => draw["x"] / 2);
}

void Measure(string name, Func<SummaryTable> summarize, int quantities)
{
    var path = Path.Combine(directory, $"{name}.bin");
    if (original)
    {
        File.WriteAllBytes(path, Snapshot(summarize()));
    }

    var reference = File.ReadAllBytes(path);
    const int warmups = 5;
    for (var trial = 1 - warmups; trial <= 9; trial++)
    {
        var prefix = $"{name},{trial}";
        if (original)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            var table = summarize();
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Verify(table);
            if (trial > 0)
            {
                times.WriteLine($"{prefix},{elapsed:F1},{bytes}");
            }

            continue;
        }

        var phasesFirst = trial % 2 == 0;
        var first = probe.Time(summarize, phasesFirst, Verify);
        var second = probe.Time(summarize, !phasesFirst, Verify);
        var (rows, phases) = phasesFirst ? (second, first) : (first, second);
        var gaps = probe.Trace(summarize, Verify);
        if (trial > 0)
        {
            times.WriteLine($"{prefix},{rows:F1},{phases:F1},{gaps}");
        }

        foreach (var request in new[] { "setup", "chains", "sort" })
        {
            for (var i = 0; i < 2; i++)
            {
                var fine = (trial + i) % 2 == 0;
                var result = probe.Stop(summarize, request, fine);
                if (trial > 0)
                {
                    stops!.WriteLine($"{prefix},{(fine ? "phases" : "rows")},{request},{result}");
                }
            }
        }
    }

    Console.WriteLine($"{name} verified ({quantities})");

    void Verify(SummaryTable table)
    {
        if (table.Count != quantities || !Snapshot(table).AsSpan().SequenceEqual(reference))
        {
            throw new InvalidOperationException($"Summary changed for {name}.");
        }
    }
}

// Keep the exact floating-point bits, including undefined diagnostics, in enumeration order.
static byte[] Snapshot(SummaryTable table)
{
    using var buffer = new MemoryStream();
    using var writer = new BinaryWriter(buffer);
    writer.Write(table.Options.Level);
    writer.Write((int)table.Options.Interval);
    foreach (var row in table)
    {
        writer.Write(row.Name);
        writer.Write(row.Mean);
        writer.Write(row.StandardDeviation);
        writer.Write(row.Lower);
        writer.Write(row.Upper);
        writer.Write(row.EffectiveSampleSize);
        writer.Write(row.RHat);
        writer.Write(row.RankNormalizedRHat);
        writer.Write(row.BulkEffectiveSampleSize);
        writer.Write(row.TailEffectiveSampleSize);
        writer.Write(row.MonteCarloStandardError);
    }

    return buffer.ToArray();
}
