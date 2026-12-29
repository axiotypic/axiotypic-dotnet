// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class ClusteringBenchmarks
{
    private const int Features = 8;
    private double[] _data = [];
    private double[] _pairs = [];
    private double[] _output = [];
    private double[] _cross = [];

    [Params(64, 256, 1024)]
    public int Rows { get; set; }

    private ReadOnlyTensorSpan<double> Observations => new(_data, [Rows, Features]);

    [GlobalSetup]
    public void Setup()
    {
        _data = Data(Rows, Features);
        _pairs = Distances.Pairwise(Observations);
        _output = new double[_pairs.Length];
        _cross = new double[Rows * Rows];
    }

    internal static double[] Data(int rows, int features)
    {
        var rng = new Pcg64Dxsm(823);
        var data = new double[rows * features];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = 2 * rng.NextDouble() - 1;
        }

        return data;
    }

    [Benchmark]
    public void PairwiseEuclidean() => Distances.Pairwise(Observations, _output);

    [Benchmark]
    public void PairwiseCosine() => Distances.Pairwise(Observations, _output, DistanceMetric.Cosine);

    [Benchmark]
    public void PairwiseCorrelation() => Distances.Pairwise(Observations, _output, DistanceMetric.Correlation);

    [Benchmark]
    public void CrossManhattan() => Distances.Cross(Observations, Observations, _cross, DistanceMetric.Manhattan);

    [Benchmark]
    public Dendrogram Single() => HierarchicalClustering.FromDistances(_pairs, LinkageMethod.Single);

    [Benchmark]
    public Dendrogram Complete() => HierarchicalClustering.FromDistances(_pairs, LinkageMethod.Complete);

    [Benchmark]
    public Dendrogram Average() => HierarchicalClustering.FromDistances(_pairs, LinkageMethod.Average);

    [Benchmark]
    public Dendrogram Weighted() => HierarchicalClustering.FromDistances(_pairs, LinkageMethod.Weighted);

    [Benchmark]
    public Dendrogram WardFromObservations() => HierarchicalClustering.Fit(Observations, LinkageMethod.Ward);
}

// The temporary runner in Clustering-performance.md uses the same inputs with and without the probe.
internal sealed class ClusteringTrial
{
    private enum Checks { Off, Merges, Batches, Fine }

    private readonly List<(string Name, long Start)> _trace = [];
    private Checks _checks;
    private CancellationTokenSource? _stop;
    private string? _request;
    private int _remaining;
    private int _position;
    private int _scan;
    private long _requested;
    private long _observed;
    private bool _record;

    internal static void Run(string[] args)
    {
        if (args is not ["original" or "probe", var directory])
        {
            throw new ArgumentException("Use original or probe followed by the results directory.", nameof(args));
        }

        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Directory.CreateDirectory(directory);
        var trial = new ClusteringTrial();
        AppContext.SetData("ClusterProbe", (Action<string>)trial.Mark);
        using var output = new StreamWriter(Path.Combine(directory, args[0] + ".csv"));
        output.WriteLine(args[0] == "original" ? "case,path,trial,total,bytes"
            : "case,path,trial,off,merges,batches,fine,distance,validation,setup,search,update,order," +
              "mergeGap,batchGap,fineGap,longestSearch,firstScans,totalScans");
        using var stops = args[0] == "original" ? null : new StreamWriter(Path.Combine(directory, "stops.csv"));
        stops?.WriteLine("case,path,trial,policy,request,observed,check,catch," +
            "distanceGroupsLeft,validationGroupsLeft,scansLeft,mergesLeft");
        foreach (var (name, rows, features) in Cases)
        {
            trial.Study(name, rows, features, directory, output, stops);
        }
    }

    internal static (string Name, int Rows, int Features)[] Cases =>
    [
        ("small", 64, 8), ("ties", 256, 8), ("large", 2048, 8), ("wide", 2048, 64), ("chain", 2048, 1),
    ];

    internal static double[] Observations(string name, int rows, int features)
    {
        // Allow for the input, its comparison copy and the working distances, plus 8 MiB for other arrays.
        var pairs = (long)rows * (rows - 1) / 2;
        if ((3 * pairs + rows * features) * sizeof(double) > (64 - 8) * 1024 * 1024)
        {
            throw new InvalidOperationException("The case exceeds the 64 MiB array budget.");
        }

        var data = ClusteringBenchmarks.Data(rows, features);
        if (name == "ties")
        {
            for (var i = 0; i < data.Length; i++)
            {
                data[i] = (i / features) % 8;
            }
        }
        else if (name == "chain")
        {
            for (var i = 0; i < rows; i++)
            {
                data[i] = i * (2 * rows - i - 1) / 2;
            }
        }

        return data;
    }

    private void Study(string name, int rows, int features, string directory, TextWriter output, TextWriter? stops)
    {
        var data = Observations(name, rows, features);
        var distances = Distances.Pairwise(new ReadOnlyTensorSpan<double>(data, [rows, features]));
        var saved = distances.ToArray();
        var file = Path.Combine(directory, name + ".bin");
        if (stops is null)
        {
            var referenceTree = HierarchicalClustering.FromDistances(distances, LinkageMethod.Average);
            File.WriteAllBytes(file, Snapshot(referenceTree));
        }

        var reference = File.ReadAllBytes(file);
        foreach (var path in new[] { "fit", "from" })
        {
            Dendrogram Cluster() => path == "fit"
                ? HierarchicalClustering.Fit(new ReadOnlyTensorSpan<double>(data, [rows, features]),
                    LinkageMethod.Average)
                : HierarchicalClustering.FromDistances(distances, LinkageMethod.Average);

            for (var iteration = -2; iteration <= 9; iteration++)
            {
                var prefix = $"{name},{path},{iteration}";
                if (stops is null)
                {
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    var start = Stopwatch.GetTimestamp();
                    var tree = Cluster();
                    var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    Verify(tree);
                    if (iteration > 0)
                    {
                        output.WriteLine($"{prefix},{elapsed:F1},{bytes}");
                    }

                    continue;
                }

                var times = new double[4];
                for (var i = 0; i < times.Length; i++)
                {
                    var index = (iteration + i + times.Length) % times.Length;
                    times[index] = Time(Cluster, (Checks)index, Verify);
                }

                var stats = Trace(Cluster, Verify, name == "chain" ? rows : 0);
                if (iteration > 0)
                {
                    output.WriteLine($"{prefix},{string.Join(',', times.Select(t => $"{t:F1}"))},{stats}");
                }

                if (rows == 2048)
                {
                    StopAt(path == "fit" ? "panel" : "chunk", 2);
                    StopAt("values", 2);
                    if (name == "chain")
                    {
                        StopAt("scan", 33);
                    }
                }

                void StopAt(string request, int occurrence)
                {
                    for (var i = 0; i < 3; i++)
                    {
                        var checks = (Checks)(1 + (iteration + i + 3) % 3);
                        var result = Stop(Cluster, checks, request, occurrence);
                        CheckInput();
                        if (iteration > 0)
                        {
                            stops.WriteLine($"{prefix},{checks},{request},{result}");
                        }
                    }
                }
            }
        }

        Console.WriteLine($"{name} verified");

        void Verify(Dendrogram tree)
        {
            if (!Snapshot(tree).AsSpan().SequenceEqual(reference))
            {
                throw new InvalidOperationException($"Different merges, heights, counts or leaves for {name}.");
            }

            CheckInput();
        }

        void CheckInput()
        {
            for (var i = 0; i < distances.Length; i++)
            {
                if (BitConverter.DoubleToInt64Bits(distances[i]) != BitConverter.DoubleToInt64Bits(saved[i]))
                {
                    throw new InvalidOperationException("Clustering changed its input.");
                }
            }
        }
    }

    internal static byte[] Snapshot(Dendrogram tree)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var merge in tree.Merges)
        {
            writer.Write(merge.Left);
            writer.Write(merge.Right);
            writer.Write(merge.Distance);
            writer.Write(merge.Count);
        }

        foreach (var leaf in tree.Leaves)
        {
            writer.Write(leaf);
        }

        return buffer.ToArray();
    }

    // Each policy includes the checks of the preceding one. Count scans within a single merge.
    private static Checks Frequency(string name, ref int scan)
    {
        if (name == "merge")
        {
            scan = 0;
        }

        return name switch
        {
            "build" or "copy" or "merge" or "order" or "end" => Checks.Merges,
            "strip" or "update" => Checks.Fine,
            "scan" => scan++ % 32 == 0 ? Checks.Batches : Checks.Fine,
            _ => Checks.Batches,
        };
    }

    private void Mark(string name)
    {
        if (_stop is null)
        {
            return;
        }

        if (_checks >= Frequency(name, ref _scan) && _stop.IsCancellationRequested)
        {
            _observed = Stopwatch.GetTimestamp();
            if (name != _trace[_position].Name)
            {
                throw new InvalidOperationException("The canceled run differs from the full trace.");
            }

            _stop.Token.ThrowIfCancellationRequested();
        }

        if (_record)
        {
            _trace.Add((name, Stopwatch.GetTimestamp()));
        }

        // Request immediately after the check, leaving this unit of work to run.
        if (name == _request && --_remaining == 0)
        {
            _requested = Stopwatch.GetTimestamp();
            _stop.Cancel();
        }

        _position++;
    }

    private double Time(Func<Dendrogram> cluster, Checks checks, Action<Dendrogram> verify)
    {
        using var source = new CancellationTokenSource();
        _stop = source;
        _checks = checks;
        _position = 0;
        var start = Stopwatch.GetTimestamp();
        var tree = cluster();
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        _stop = null;
        verify(tree);
        return elapsed;
    }

    private string Trace(Func<Dendrogram> cluster, Action<Dendrogram> verify, int expectedFirst)
    {
        _trace.Clear();
        _record = true;
        Time(cluster, Checks.Fine, verify);
        _record = false;
        if (_trace.Count == 0 || _trace[^1].Name != "end")
        {
            throw new InvalidOperationException("Apply the probe to the temporary copy.");
        }

        // Sum timestamp ticks before converting, since one short scan can take less than a TimeSpan tick.
        var phases = new long[6];
        var gaps = new long[3];
        long searchStart = 0;
        long longestSearch = 0;
        var previous = new long[3];
        var scan = 0;
        var total = 0;
        var first = 0;
        for (var i = 0; i < _trace.Count; i++)
        {
            var (name, start) = _trace[i];
            var frequency = Frequency(name, ref scan);
            for (var policy = (int)frequency - 1; policy < gaps.Length; policy++)
            {
                if (i > 0)
                {
                    var gap = start - previous[policy];
                    gaps[policy] = Math.Max(gaps[policy], gap);
                }

                previous[policy] = start;
            }

            if (name == "end")
            {
                break;
            }

            if (name == "merge")
            {
                searchStart = start;
            }
            else if (name == "scan")
            {
                total++;
            }
            else if (name == "update")
            {
                longestSearch = Math.Max(longestSearch, start - searchStart);
                if (first == 0)
                {
                    first = scan;
                }
            }

            var phase = name switch
            {
                "build" or "copy" or "panel" or "chunk" or "strip" => 0,
                "validate" or "values" => 1,
                "setup" => 2,
                "merge" or "scan" => 3,
                "update" => 4,
                "order" => 5,
                _ => throw new InvalidOperationException(name),
            };
            phases[phase] += _trace[i + 1].Start - start;
        }

        if (expectedFirst != 0 && first != expectedFirst)
        {
            throw new InvalidOperationException("The first search did not visit every row.");
        }

        var times = phases.Concat(gaps).Append(longestSearch).Select(t => $"{t * 1e6 / Stopwatch.Frequency:F1}");
        return $"{string.Join(',', times)},{first},{total}";
    }

    private string Stop(Func<Dendrogram> cluster, Checks checks, string request, int occurrence)
    {
        using var source = new CancellationTokenSource();
        _stop = source;
        _checks = checks;
        _request = request;
        _remaining = occurrence;
        _position = 0;
        try
        {
            cluster();
            throw new InvalidOperationException($"Missed stop during {request}.");
        }
        catch (OperationCanceledException error) when (error.CancellationToken == source.Token
            && source.IsCancellationRequested)
        {
            var caught = Stopwatch.GetTimestamp();
            var check = Stopwatch.GetElapsedTime(_requested, _observed).TotalMicroseconds;
            var delay = Stopwatch.GetElapsedTime(_requested, caught).TotalMicroseconds;
            var left = _trace.GetRange(_position, _trace.Count - _position);
            var distance = left.Count(item => item.Name is "panel" or "strip" or "chunk");
            var validation = left.Count(item => item.Name == "values");
            var scans = left.Count(item => item.Name == "scan");
            var merges = left.Count(item => item.Name == "update");
            return $"{_trace[_position].Name},{check:F1},{delay:F1},{distance},{validation},{scans},{merges}";
        }
        finally
        {
            _stop = null;
            _request = null;
        }
    }
}
