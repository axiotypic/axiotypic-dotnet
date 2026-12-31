#!/usr/bin/env -S dotnet --
#:project ../src/Axiotypic.MachineLearning/Axiotypic.MachineLearning.csproj
#:property IsPackable=false
#:property PublishAot=false

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;

// Each case gets a fresh process, because the peak memory of a process never falls. The argument "tolerance" compares
// the default tolerance with none.
(string Method, int Rows, int Columns, int Clusters, int Workers)[] cases =
[
    ("fit", 200_000, 10, 8, 1),
    ("fit", 200_000, 10, 64, 1),
    ("fit", 200_000, 10, 512, 1),
    ("fit", 200_000, 10, 8, 4),
    ("fit", 200_000, 10, 64, 4),
    ("fit", 200_000, 10, 512, 4),
    ("fit", 50_000, 10, 64, 4),
    ("fit", 50_000, 100, 64, 4),
    ("assign", 200_000, 10, 8, 1),
    ("assign", 200_000, 10, 64, 1),
    ("assign", 200_000, 10, 512, 1),
    ("all pairs", 200_000, 10, 8, 1),
    ("all pairs", 200_000, 10, 64, 1),
    ("all pairs", 200_000, 10, 512, 1),
];

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length == 0)
{
    string[] names =
    [
        "method", "rows", "columns", "clusters", "workers", "iterations", "first_ms", "repeat_ms", "peak_growth_mib",
        "allocated_mib", "all_distances_mib",
    ];
    Console.WriteLine(string.Join(',', names));
    for (var i = 0; i < cases.Length; i++)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        if (string.Equals(Path.GetFileNameWithoutExtension(start.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        }

        start.ArgumentList.Add(i.ToString(CultureInfo.InvariantCulture));
        using var process = Process.Start(start)!;
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            return process.ExitCode;
        }
    }

    return 0;
}

if (args[0] == "tolerance")
{
    CompareTolerances();
    return 0;
}

var (method, rows, columns, clusters, workers) = cases[int.Parse(args[0], CultureInfo.InvariantCulture)];
var values = Uniform(rows * columns);
var x = Tensor.Create(values, [rows, columns]);
var first = Tensor.Create(values[..(clusters * columns)], [clusters, columns]);
var options = new FitOptions { Seed = 1, MaxDegreeOfParallelism = workers };

// The loose tolerance ends each fit after a few iterations. Divide the time by them.
var plan = Clusterers.KMeansFrom(first, tolerance: 0.01);
var model = method == "fit" ? null : plan.Fit(Tensor.Create(values[..(1000 * columns)], [1000, columns]), options);
var labels = new int[rows];

using var current = Process.GetCurrentProcess();
var before = current.PeakWorkingSet64;
var allocated = GC.GetTotalAllocatedBytes(precise: true);
var once = Measure();
allocated = GC.GetTotalAllocatedBytes(precise: true) - allocated;
current.Refresh();
var growth = current.PeakWorkingSet64 - before;
var repeats = new double[5];
for (var i = 0; i < repeats.Length; i++)
{
    repeats[i] = Measure();
}

if (method == "all pairs" && !labels.AsSpan().SequenceEqual(model!.Assign(x)))
{
    throw new InvalidOperationException("The blocks gave other clusters than all the distances together.");
}

Array.Sort(repeats);
const double MiB = 1024 * 1024;
var iterations = method == "fit" ? model!.Iterations : 1;
var allDistances = (double)rows * clusters * sizeof(double);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"{method},{rows},{columns},{clusters},{workers},{iterations},{once:F1},{repeats[2]:F1},") +
    string.Create(CultureInfo.InvariantCulture, $"{growth / MiB:F1},{allocated / MiB:F1},{allDistances / MiB:F1}"));
return 0;

double Measure()
{
    var start = Stopwatch.GetTimestamp();
    switch (method)
    {
        case "fit":
            model = plan.Fit(x, options);
            break;
        case "assign":
            model!.AssignInto(x.AsReadOnlyTensorSpan(), labels);
            break;
        default:
            AssignFromAllDistances();
            break;
    }

    return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
}

void AssignFromAllDistances()
{
    var distances = new double[rows * clusters];
    Distances.Cross(x.AsReadOnlyTensorSpan(), model!.Centers, distances, DistanceMetric.SquaredEuclidean);
    for (var row = 0; row < rows; row++)
    {
        var candidates = distances.AsSpan(row * clusters, clusters);
        var best = 0;
        for (var cluster = 1; cluster < clusters; cluster++)
        {
            if (candidates[cluster] < candidates[best])
            {
                best = cluster;
            }
        }

        labels[row] = best;
    }
}

static void CompareTolerances()
{
    var x = Tensor.Create(Uniform(1_000_000), [100_000, 10]);
    Console.WriteLine(string.Join(',', ["seed", "tolerance", "iterations", "sum"]));
    foreach (var seed in (ulong[])[1, 2, 3, 4, 5])
    {
        foreach (var tolerance in (double[])[0, 1e-5])
        {
            var model = Clusterers.KMeans(8, starts: 1, tolerance, maxIterations: 5000).Fit(x, new FitOptions { Seed = seed });
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{seed},{tolerance},{model.Iterations},{model.SumOfSquaredDistances:F1}"));
        }
    }
}

static double[] Uniform(int count)
{
    var random = new Philox(1493);
    var values = new double[count];
    for (var i = 0; i < values.Length; i++)
    {
        values[i] = random.NextDouble();
    }

    return values;
}
