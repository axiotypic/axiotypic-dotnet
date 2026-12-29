#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
#:include Cases.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
var output = Directory.CreateDirectory(args[0]).FullName;
var rounds = args.Contains("smoke") ? 1 : 9;
using var times = File.CreateText(Path.Combine(output, "runs.csv"));
times.WriteLine("case,workers,live,round,ms,bytes");
foreach (var batch in args.Contains("shuffle") ? Batch.Shuffles() : Batch.All())
{
    Console.WriteLine(batch.Name);
    byte[]? expected = null;
    using var source = new CancellationTokenSource();
    for (var i = -2; i < rounds; i++)
    {
        foreach (var workers in i % 2 == 0 ? new[] { 1, 2 } : new[] { 2, 1 })
        {
            foreach (var live in i % 2 == 0 ? new[] { false, true } : new[] { true, false })
            {
                var token = live ? source.Token : CancellationToken.None;
                var allocated = GC.GetTotalAllocatedBytes(precise: true);
                var start = Stopwatch.GetTimestamp();
                var result = batch.Run(workers, token);
                var elapsed = Stopwatch.GetElapsedTime(start);
                var bytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
                var snapshot = Batch.Snapshot(result);
                expected ??= snapshot;
                if (!expected.AsSpan().SequenceEqual(snapshot))
                {
                    throw new InvalidOperationException($"Different {batch.Name} result, workers={workers}, live={live}.");
                }

                if (i >= 0)
                {
                    times.WriteLine($"{batch.Name},{workers},{live},{i},{elapsed.TotalMilliseconds},{bytes}");
                }
            }
        }
    }

    File.WriteAllBytes(Path.Combine(output, $"{batch.Name}.json"), expected!);
}
