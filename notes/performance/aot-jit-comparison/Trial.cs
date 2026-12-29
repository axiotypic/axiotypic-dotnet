#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:project ../../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:project ../../../numerics/src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
#:include Workload.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using FilePerformance;

var start = Stopwatch.GetTimestamp();
if (args.Length == 0)
{
    Console.WriteLine(AppContext.BaseDirectory);
    Console.WriteLine($"Dynamic={RuntimeFeature.IsDynamicCodeCompiled} V128={Vector128.IsHardwareAccelerated} "
        + $"V256={Vector256.IsHardwareAccelerated} AVX2={Avx2.IsSupported} FMA={Fma.IsSupported}");
    return;
}

var task = Workload.Create(args[0]);
var prepared = Stopwatch.GetTimestamp();
task.Run();
var done = Stopwatch.GetTimestamp();
var setup = Stopwatch.GetElapsedTime(start, prepared).TotalMilliseconds;
var first = Stopwatch.GetElapsedTime(prepared, done).TotalMilliseconds;
Console.WriteLine(FormattableString.Invariant($"{setup:R},{first:R}"));
if (args.Length > 1 && args[1] == "server")
{
    while (Console.ReadLine() is string line && line.Length > 0)
    {
        if (line == "check")
        {
            var values = task.Results().Select(v => v.ToString("R", CultureInfo.InvariantCulture));
            Console.WriteLine(string.Join(',', values));
            continue;
        }

        var count = int.Parse(line, CultureInfo.InvariantCulture);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var begin = Stopwatch.GetTimestamp();
        for (var i = 0; i < count; i++)
        {
            task.Run();
        }

        var elapsed = Stopwatch.GetElapsedTime(begin).TotalMilliseconds;
        var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine(FormattableString.Invariant($"{elapsed / count:R},{bytes / count}"));
    }
}
