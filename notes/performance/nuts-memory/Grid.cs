// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics.Tensors;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace NutsMemory;

internal static class Grid
{
    internal static double[] Points() => Enumerable.Range(0, 4096).Select(i => i * 4.0 / 4095 - 2).ToArray();

    internal static void Run(string output)
    {
        var sample = NutsSampler.Sample(Trial.Create("grid"), new NutsOptions(1) { MaxDegreeOfParallelism = 4 });
        var points = Points();
        using var process = Process.GetCurrentProcess();
        using var log = new StreamWriter(File.Open(output, FileMode.CreateNew, FileAccess.Write));
        log.WriteLine("round,storedFirst,projectMs,projectCpuMs,projectBytes,readMs,readCpuMs,readBytes," +
            "recomputeMs,recomputeCpuMs,recomputeBytes,maxError");

        // Discard two rounds. Alternate the order of the two ways of computing the same 4,096 means.
        for (var round = -2; round < 8; round++)
        {
            var storedFirst = round % 2 == 0;
            var recompute = storedFirst ? default : Measure(() => Recompute(sample, points));
            var project = Measure(() => sample.ToPosterior());
            var read = Measure(() => Read(project.Result["rate"]));
            if (storedFirst)
            {
                recompute = Measure(() => Recompute(sample, points));
            }

            var error = read.Result.Zip(recompute.Result!, (a, b) => Math.Abs(a - b)).Max();
            if (!(error <= 1e-12))
            {
                throw new InvalidOperationException($"The mean curves differ by {error}.");
            }

            if (round >= 0)
            {
                log.WriteLine($"{round},{storedFirst},{project.Fields},{read.Fields},{recompute.Fields},{error}");
            }
        }

        (T Result, string Fields) Measure<T>(Func<T> operation)
        {
            process.Refresh();
            var cpu = process.TotalProcessorTime;
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var start = Stopwatch.GetTimestamp();
            var result = operation();
            var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var bytes = GC.GetTotalAllocatedBytes(precise: true) - before;
            process.Refresh();
            return (result, $"{ms},{(process.TotalProcessorTime - cpu).TotalMilliseconds},{bytes}");
        }
    }

    private static double[] Read(VariableDraws rates)
    {
        var sum = new double[rates.Length];
        for (var chain = 0; chain < rates.Chains; chain++)
        {
            var values = rates.ChainValues(chain);
            for (var i = 0; i < rates.DrawsPerChain; i++)
            {
                if (!values.TryGetSpan([i, 0], rates.Length, out var row))
                {
                    throw new InvalidOperationException("Expected contiguous predictions.");
                }

                TensorPrimitives.Add<double>(sum, row, sum);
            }
        }

        TensorPrimitives.Divide<double>(sum, rates.Chains * rates.DrawsPerChain, sum);
        return sum;
    }

    // This model has two unconstrained coefficients in declaration order.
    private static double[] Recompute(NutsSample sample, double[] points)
    {
        var sum = new double[points.Length];
        var row = new double[points.Length];
        foreach (var chain in sample.Chains)
        {
            var positions = chain.Positions;
            for (var i = 0; i < sample.Options.Draws; i++)
            {
                TensorPrimitives.Multiply<double>(points, positions[i, 1], row);
                TensorPrimitives.Add<double>(row, positions[i, 0], row);
                TensorPrimitives.Sigmoid<double>(row, row);
                TensorPrimitives.Add<double>(sum, row, sum);
            }
        }

        TensorPrimitives.Divide<double>(sum, sample.Chains.Count * sample.Options.Draws, sum);
        return sum;
    }
}
