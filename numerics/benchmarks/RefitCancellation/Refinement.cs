#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
#:include Cases.cs
#:include RefinementTrace.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

if (args is not ([_, _] or [_, _, "smoke"]) || args[0] is not ("control" or "check" or "trace" or "both"))
{
    throw new ArgumentException("Usage: Refinement.cs control|check|trace|both output-directory [smoke]");
}

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
var variant = args[0];
var directory = Directory.CreateDirectory(args[1]).FullName;
var rounds = args.Length == 3 ? 1 : 9;
var trace = variant is "trace" or "both" ? new RefinementTrace() : null;
trace?.Install();
using var times = File.CreateText(Path.Combine(directory, $"{variant}.csv"));
using var stops = trace is null ? null : File.CreateText(Path.Combine(directory, $"{variant}-stops.csv"));
times.WriteLine("case,workers,token,round,calls,us,cpuUs,bytes");
stops?.WriteLine("workers,request,round,bytes,active,exitUs,catchUs,lateBodies,evaluate,solve,qr,refine,refined,rows,evaluated");
using var process = Process.GetCurrentProcess();

Standalone(16, 1024);
Standalone(65_536, 2);

var (column, counts, _) = Batch.Data(65_536);
var design = new DesignMatrixBuilder().Intercept().Continuous("x", column).Build();
var spec = new RegressionSpec(design, Response.Gaussian(Array.ConvertAll(counts, v => (double)v)), Link.Identity);
var fit = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
using var live = new CancellationTokenSource();
byte[]? reference = null;
for (var round = -3; round < rounds; round++)
{
    foreach (var workers in round % 2 == 0 ? new[] { 1, 2 } : new[] { 2, 1 })
    {
        foreach (var useToken in round % 2 == 0 ? new[] { false, true } : new[] { true, false })
        {
            var token = useToken ? live.Token : CancellationToken.None;
            trace?.Begin();
            var cpu = process.TotalProcessorTime;
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var start = Stopwatch.GetTimestamp();
            var result = Run(workers, token);
            var end = Stopwatch.GetTimestamp();
            var bytes = GC.GetTotalAllocatedBytes(precise: true) - before;
            Record("gaussian", workers, useToken ? "live" : "default", round, 1, start, end, cpu, bytes);

            trace?.Complete(end);
            var snapshot = Batch.Snapshot(result);
            reference ??= Reference("gaussian", snapshot);
            if (result.Statistics.Count != 8 || !snapshot.AsSpan().SequenceEqual(reference))
            {
                throw new InvalidOperationException("Unexpected permutation statistics, failures or probability bounds.");
            }
        }

        if (trace is null)
        {
            continue;
        }

        foreach (var point in new[] { "before", "qr", "gradient" })
        {
            using var source = new CancellationTokenSource();
            trace.Begin(source, point);
            var before = GC.GetTotalAllocatedBytes(precise: true);
            try
            {
                Run(workers, source.Token);
                throw new InvalidOperationException($"Returned a result after a request at {point}.");
            }
            catch (OperationCanceledException error) when (error.CancellationToken == source.Token && source.IsCancellationRequested)
            {
                var end = Stopwatch.GetTimestamp();
                var bytes = GC.GetTotalAllocatedBytes(precise: true) - before;
                var row = trace.Stop(end, variant == "both", workers);
                if (round >= 0)
                {
                    stops!.WriteLine($"{workers},{point},{round},{bytes},{row}");
                }
            }
        }
    }
}

Console.WriteLine($"{variant} verified");

RegressionPermutationTest Run(int workers, CancellationToken token) =>
    RegressionPermutationTest.Compare(fit, spec, 8, 17, maxDegreeOfParallelism: workers, cancellationToken: token);

void Standalone(int rows, int calls)
{
    var (x, counts, _) = Batch.Data(rows);
    var design = new double[2 * rows];
    for (var i = 0; i < rows; i++)
    {
        design[2 * i] = 1;
        design[2 * i + 1] = x[i];
    }

    var y = Array.ConvertAll(counts, v => (double)v);
    var solver = LeastSquares.Create(new ReadOnlyTensorSpan<double>(design, [rows, 2]));
    var solutions = new LeastSquaresResult[calls];
    var name = $"solve-{rows}";
    using var buffer = new MemoryStream();
    using var writer = new BinaryWriter(buffer);
    byte[]? expected = null;
    for (var round = -3; round < rounds; round++)
    {
        var cpu = process.TotalProcessorTime;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < calls; i++)
        {
            solutions[i] = solver.Solve<double>(y);
        }

        var end = Stopwatch.GetTimestamp();
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Record(name, 1, "default", round, calls, start, end, cpu, bytes);
        foreach (var solution in solutions)
        {
            buffer.SetLength(0);
            foreach (var coefficient in solution.Coefficients)
            {
                writer.Write(coefficient);
            }

            foreach (var residual in solution.Residuals)
            {
                writer.Write(residual);
            }

            expected ??= Reference(name, buffer.ToArray());
            if (!expected.AsSpan().SequenceEqual(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)))
            {
                throw new InvalidOperationException($"Different coefficients or residuals in {name}.");
            }
        }
    }
}

byte[] Reference(string name, byte[] values)
{
    var path = Path.Combine(directory, name + ".bin");
    // A reverse-order run must also compare the control with the original reference.
    if (variant == "control" && !File.Exists(path))
    {
        File.WriteAllBytes(path, values);
    }

    return File.ReadAllBytes(path);
}

void Record(string name, int workers, string token, int round, int calls, long start, long end, TimeSpan cpu, long bytes)
{
    var used = process.TotalProcessorTime - cpu;
    if (round >= 0)
    {
        var elapsed = Stopwatch.GetElapsedTime(start, end).TotalMicroseconds;
        times.WriteLine($"{name},{workers},{token},{round},{calls},{elapsed / calls:F4},{used.TotalMicroseconds / calls:F4},{bytes / calls}");
    }
}
