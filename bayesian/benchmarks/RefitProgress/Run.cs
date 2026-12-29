#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include Batch.cs
#:include Latest.cs
#:include Trial.cs
#:include StopProbe.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.Benchmarks;

if (args is not ["complete" or "stop", var output])
{
    Console.Error.WriteLine("Usage: Run.cs (complete | stop) output.csv");
    return 2;
}

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var observers = Enum.GetValues<Observer>();
using var csv = new StreamWriter(output);
csv.WriteLine("method,workers,stage,trial,observer,totalUs,bytes,publications,activeReads,finished,canceled," +
    "peak,workerUs,returnUs");
foreach (var influence in new[] { false, true })
{
    var batch = new Batch(influence);
    var complete = batch.Run(1, null, CancellationToken.None);
    complete.Verify(batch.Schedule);
    var failed = batch.Run(1, null, CancellationToken.None, fail: true);
    failed.Verify(batch.Schedule, failed: true);
    foreach (var workers in new[] { 1, 2 })
    {
        if (args[0] == "complete")
        {
            Trial.IdleReader(batch, workers, complete);
            foreach (var observer in observers)
            {
                Trial.Measure(batch, workers, observer, failed, fail: true);
            }

            Run("complete");
        }
        else
        {
            Run("fit");
            if (!influence)
            {
                Run("score");
            }
        }

        void Run(string stage)
        {
            for (var trial = -2; trial <= 10; trial++)
            {
                for (var i = 0; i < observers.Length; i++)
                {
                    var observer = observers[(i + trial + observers.Length) % observers.Length];
                    var result = stage == "complete" ? Trial.Measure(batch, workers, observer, complete)
                        : Trial.Measure(batch, workers, observer, complete, stopAt: stage);
                    if (trial > 0)
                    {
                        csv.WriteLine($"{batch.Name},{workers},{stage},{trial},{observer},{result}");
                    }
                }
            }

            Console.WriteLine($"{batch.Name} {workers} {stage} verified");
        }
    }
}

foreach (var units in new[] { 4, 400, 4000 })
{
    var schedule = Enumerable.Range(0, units).Select(i => new UnitState(i, (ulong)i)).ToArray();
    _ = new Latest(schedule);
    var start = GC.GetAllocatedBytesForCurrentThread();
    var latest = new Latest(schedule);
    var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
    GC.KeepAlive(latest);
    Console.WriteLine($"{units} units, {bytes} bytes for the monitor");
}

return 0;
