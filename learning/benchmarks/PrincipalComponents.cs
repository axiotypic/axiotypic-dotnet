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
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

var culture = CultureInfo.InvariantCulture;
const int Launches = 3;
const int Kept = 5;
(int Rows, int Columns)[] sizes = [(1_000, 10), (10_000, 20), (100_000, 50), (1_000, 200), (100, 2_000)];

// "Data" only makes the rows, so its peak memory is the part that does not belong to a fit.
string[] methods = ["Data", "Fit", "Covariance"];
if (args.Length == 0)
{
    Console.Out.WriteLine("rows,columns,method,first_ms,repeat_ms,fit_bytes,project_ms,project_bytes,peak_mib,total_variance");
    foreach (var (rows, columns) in sizes)
    {
        foreach (var method in methods)
        {
            // Each launch gets a fresh process. Report the median of each column.
            var runs = Enumerable.Range(0, Launches).Select(_ => Launch(rows, columns, method)).ToArray();
            var medians = Enumerable.Range(0, runs[0].Length)
                .Select(i => Median([.. runs.Select(run => run[i])]).ToString("G6", culture));
            Console.WriteLine(string.Create(culture, $"{rows},{columns},{method},{string.Join(',', medians)}"));
        }
    }

    return;
}

Run(int.Parse(args[0], culture), int.Parse(args[1], culture), args[2]);

static double[] Launch(int rows, int columns, string method)
{
    var start = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true };
    if (string.Equals(Path.GetFileNameWithoutExtension(start.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
    {
        start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
    }

    start.ArgumentList.Add(rows.ToString(CultureInfo.InvariantCulture));
    start.ArgumentList.Add(columns.ToString(CultureInfo.InvariantCulture));
    start.ArgumentList.Add(method);
    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0
        ? [.. output.Split(',').Select(value => double.Parse(value, CultureInfo.InvariantCulture))]
        : throw new InvalidOperationException($"{method} failed for {rows} rows and {columns} columns.");
}

static void Run(int rows, int columns, string method)
{
    var x = MakeRows(rows, columns);
    var plan = Transforms.PrincipalComponents(Kept);
    Func<double> fit = method switch
    {
        "Data" => () => 0,
        "Fit" => () => plan.Fit(x).TotalVariance,
        "Covariance" => () => FitCovariance(x, rows, columns),
        _ => throw new ArgumentException($"Unknown method '{method}'."),
    };

    var watch = Stopwatch.StartNew();
    var total = fit();
    var first = watch.Elapsed.TotalMilliseconds;
    // Read the peak now, before repeated fits leave garbage of their own.
    using var self = Process.GetCurrentProcess();
    var peak = self.PeakWorkingSet64 / 1048576.0;

    // Repeat for about a second, but at least three times.
    var times = new List<double>();
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var all = Stopwatch.StartNew(); times.Count < 3 || all.Elapsed.TotalSeconds < 1 && times.Count < 1_000;)
    {
        watch.Restart();
        _ = fit();
        times.Add(watch.Elapsed.TotalMilliseconds);
    }

    var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)times.Count;
    var (project, projectBytes) = method == "Fit" ? Project(plan.Fit(x), x, rows) : (0, 0);
    Console.Write(string.Join(',', new[] { first, Median(times), bytes, project, projectBytes, peak, total }
        .Select(value => value.ToString("R", CultureInfo.InvariantCulture))));
}

static (double Milliseconds, double Bytes) Project(FittedPrincipalComponents fitted, Tensor<double> x, int rows)
{
    var destination = new double[rows * fitted.ComponentCount];
    var times = new double[200];
    long bytes = 0;
    for (var i = 0; i < times.Length; i++)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        fitted.TransformInto(x.AsReadOnlyTensorSpan(), destination);
        times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        bytes = GC.GetAllocatedBytesForCurrentThread() - before;
    }

    return (Median(times), bytes);
}

// Center the rows, add up their products and decompose the covariance matrix.
static double FitCovariance(Tensor<double> x, int rows, int columns)
{
    var data = new double[rows * columns];
    x.FlattenTo(data);
    var means = new double[columns];
    for (var row = 0; row < rows; row++)
    {
        TensorPrimitives.Add(means, data.AsSpan(row * columns, columns), means);
    }

    TensorPrimitives.Divide(means, rows, means);
    var covariance = new double[columns * columns];
    for (var row = 0; row < rows; row++)
    {
        var values = data.AsSpan(row * columns, columns);
        TensorPrimitives.Subtract(values, means, values);
        for (var j = 0; j < columns; j++)
        {
            // Only the lower triangle, because the matrix is symmetric.
            var target = covariance.AsSpan(j * columns, j + 1);
            TensorPrimitives.MultiplyAdd(values[..(j + 1)], values[j], target, target);
        }
    }

    for (var j = 0; j < columns; j++)
    {
        for (var k = 0; k <= j; k++)
        {
            covariance[k * columns + j] = covariance[j * columns + k] /= rows;
        }
    }

    var eigen = SymmetricEigenDecomposition.Create(new ReadOnlyTensorSpan<double>(covariance, [columns, columns]));
    return TensorPrimitives.Sum(eigen.Eigenvalues);
}

// Rows that vary mostly in five shared directions, with noise in every column.
static Tensor<double> MakeRows(int rows, int columns)
{
    var random = new Philox(1494);
    var weights = new double[Kept * columns];
    foreach (ref var weight in weights.AsSpan())
    {
        weight = random.NextDouble() * 2 - 1;
    }

    var values = new double[rows * columns];
    for (var row = 0; row < rows; row++)
    {
        var output = values.AsSpan(row * columns, columns);
        foreach (ref var value in output)
        {
            value = (random.NextDouble() - 0.5) * 0.5;
        }

        for (var k = 0; k < Kept; k++)
        {
            TensorPrimitives.MultiplyAdd(weights.AsSpan(k * columns, columns), (random.NextDouble() - 0.5) * (Kept - k), output, output);
        }
    }

    return Tensor.Create(values, [rows, columns]);
}

static double Median(IReadOnlyList<double> values)
{
    var sorted = values.Order().ToArray();
    return (sorted[sorted.Length / 2] + sorted[(sorted.Length - 1) / 2]) / 2;
}
