// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Statistics;

namespace Axiotypic.Numerics.Benchmarks;

// The temporary entry point supplies the new calls so this file also builds with the original library.
internal static class ClusteringComparison
{
    internal delegate Dendrogram WithToken(ReadOnlyTensorSpan<double> observations, ReadOnlySpan<double> distances,
        CancellationToken token, Action<string>? started);

    internal static void Run(string directory, WithToken? withToken = null)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Directory.CreateDirectory(directory);
        var file = withToken is null ? "control" : "revised";
        using var output = new StreamWriter(Path.Combine(directory, file + ".csv"));
        output.WriteLine("case,path,trial,variant,us,bytes,cpuUs");
        foreach (var (name, rows, features) in ClusteringTrial.Cases)
        {
            Compare(name, rows, features, directory, output, withToken);
            Console.WriteLine($"{name} verified");
        }
    }

    private static void Compare(string name, int rows, int features, string directory, TextWriter output,
        WithToken? withToken)
    {
        var data = ClusteringTrial.Observations(name, rows, features);
        ReadOnlyTensorSpan<double> Rows() => new(data, [rows, features]);
        var distances = Distances.Pairwise(Rows());
        var saved = distances.ToArray();
        var file = Path.Combine(directory, name + ".bin");
        if (withToken is null)
        {
            var tree = HierarchicalClustering.FromDistances(distances, LinkageMethod.Average);
            File.WriteAllBytes(file, ClusteringTrial.Snapshot(tree));
        }

        var reference = File.ReadAllBytes(file);
        using var process = Process.GetCurrentProcess();
        using var live = new CancellationTokenSource();
        string[] variants = withToken is null ? ["original"] : ["original", "none", "live"];
        for (var trial = -2; trial <= 9; trial++)
        {
            var cpu = process.TotalProcessorTime;
            var before = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            var pairs = Distances.Pairwise(Rows());
            Record(trial, "pairs", "pairwise", start, before, cpu);
            Check(pairs);

            foreach (var path in new[] { "fit", "from" })
            {
                var fit = path == "fit";
                for (var i = 0; i < variants.Length; i++)
                {
                    var variant = variants[(trial + 3 + i) % variants.Length];
                    var token = variant == "live" ? live.Token : CancellationToken.None;
                    cpu = process.TotalProcessorTime;
                    before = GC.GetAllocatedBytesForCurrentThread();
                    start = Stopwatch.GetTimestamp();
                    var tree = variant == "original"
                        ? fit ? HierarchicalClustering.Fit(Rows(), LinkageMethod.Average)
                            : HierarchicalClustering.FromDistances(distances, LinkageMethod.Average)
                        : withToken!(Rows(), fit ? default : distances, token, null);
                    Record(trial, path, variant, start, before, cpu);
                    if (!ClusteringTrial.Snapshot(tree).AsSpan().SequenceEqual(reference))
                    {
                        throw new InvalidOperationException("The trees differ.");
                    }

                    Check(distances);
                }

                if (withToken is not null && rows == 2048)
                {
                    Stop(fit ? "DistanceBlock" : "Copy", 2);
                    Stop("Validate", 2);
                    if (name == "chain")
                    {
                        Stop("ContinueSearch", 1);
                    }
                }

                void Stop(string step, int remaining)
                {
                    using var source = new CancellationTokenSource();
                    long requested = 0;
                    void Started(string unit)
                    {
                        if (source.IsCancellationRequested)
                        {
                            throw new InvalidOperationException("Another block started after the request.");
                        }

                        if (unit == step && --remaining == 0)
                        {
                            requested = Stopwatch.GetTimestamp();
                            source.Cancel();
                        }
                    }

                    Action<string> observe = Started;
                    var allocated = GC.GetAllocatedBytesForCurrentThread();
                    try
                    {
                        withToken!(Rows(), fit ? default : distances, source.Token, observe);
                        throw new InvalidOperationException($"Missed stop during {step}.");
                    }
                    catch (OperationCanceledException error) when (source.IsCancellationRequested &&
                        error.CancellationToken == source.Token)
                    {
                        Record(trial, path, step, requested, allocated);
                    }

                    Check(distances);
                }
            }
        }

        void Record(int iteration, string path, string variant, long start, long before, TimeSpan? cpu = null)
        {
            var us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (iteration > 0)
            {
                var consumed = (process.TotalProcessorTime - cpu)?.TotalMicroseconds;
                output.WriteLine($"{name},{path},{iteration},{variant},{us:F1},{bytes},{consumed:F1}");
            }
        }

        void Check(double[] input)
        {
            for (var i = 0; i < saved.Length; i++)
            {
                if (BitConverter.DoubleToInt64Bits(input[i]) != BitConverter.DoubleToInt64Bits(saved[i]))
                {
                    throw new InvalidOperationException("The distances differ.");
                }
            }
        }
    }
}
