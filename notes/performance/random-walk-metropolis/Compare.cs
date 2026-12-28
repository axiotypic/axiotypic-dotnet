#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:project ../../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include ../../../eng/test/AllocationCounter.cs
#:include Walk.cs
#:include Targets.cs
#:include Trial.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.Testing;
using MetropolisTrial;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is not ["run" or "check", var path])
{
    Console.Error.WriteLine("Use check <new.csv> for one seed or run <new.csv> for repeated measurements.");
    return 1;
}

using var source = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    source.Cancel();
};

using var writer = new StreamWriter(File.Open(path, FileMode.CreateNew, FileAccess.Write)) { AutoFlush = true };
writer.WriteLine("case,seed,order,coordinate,ms,bytes,acceptance,outside,divergences,depthHits,mean,variance,correlation," +
    "rhat,bulk,tail,bulkPerSecond,tailPerSecond");
Trial?[] cases = [Trial.Normal, null, Trial.Small, Trial.Large, Trial.Correlated, Trial.Bounded, Trial.Separated, Trial.Simulator];
var token = source.Token;
var repeat = args[0] == "run";
if (repeat)
{
    // Warm the two sampling loops and rank calculations before collecting repeated in-process times.
    foreach (var trial in cases)
    {
        _ = Estimate.From(Sample(trial, 82400).First);
    }
}

for (var run = 0; run < (repeat ? 5 : 1); run++)
{
    var seed = 82401UL + (ulong)run;
    if (run > 0)
    {
        Array.Reverse(cases);
    }

    for (var i = 0; i < cases.Length; i++)
    {
        token.ThrowIfCancellationRequested();
        var trial = cases[i];
        var before = AllocationCounter.Start();
        var start = Stopwatch.GetTimestamp();
        var fit = Sample(trial, seed);
        var elapsed = Stopwatch.GetElapsedTime(start);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        var correlation = fit.Second is null ? "" : fit.Correlation().ToString("G10", CultureInfo.InvariantCulture);
        Write(0, trial == Trial.Bounded ? fit.Probabilities() : fit.First);
        if (fit.Second is not null)
        {
            Write(1, fit.Second);
        }

        void Write(int coordinate, double[][] values)
        {
            var estimate = Estimate.From(values);
            var (rhat, bulk, tail) = estimate.Ranks;
            writer.WriteLine($"{trial?.Name ?? "nuts"},{seed},{i},{coordinate},{elapsed.TotalMilliseconds:F4},{bytes}," +
                $"{fit.Acceptance:G10},{fit.Outside},{fit.Divergences},{fit.DepthHits}," +
                $"{estimate.Mean:G10},{estimate.Variance:G10},{correlation},{rhat:G10},{bulk:G10},{tail:G10}," +
                $"{bulk / elapsed.TotalSeconds:F2},{tail / elapsed.TotalSeconds:F2}");
        }
    }
}

return 0;

Fit Sample(Trial? trial, ulong seed) => trial is null ? Trial.Nuts(seed, token) : trial.Sample(seed, token);
