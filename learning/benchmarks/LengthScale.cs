#!/usr/bin/env -S dotnet --
#:project ../src/Axiotypic.MachineLearning.GaussianProcesses/Axiotypic.MachineLearning.GaussianProcesses.csproj
#:property IsPackable=false
#:property PublishAot=false

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.GaussianProcesses;

// Compares a search for the length scale with one fixed fit at the length scale that it finds. Every case runs in a new
// process, because the peak working set of a process never falls. The last column is the growth of that peak during the
// first fit, without the code and data that were already loaded.
const double Noise = 0.01;
const double Start = 1;
if (args is [var method, var size, var given])
{
    Console.Out.WriteLine(Measure(method, int.Parse(size, CultureInfo.InvariantCulture), Number(given)));
    return;
}

Console.Out.WriteLine("rows,method,length_scale,converged,factorizations,milliseconds,peak_growth_mib");
foreach (var rows in new[] { 250, 500, 1000, 2000 })
{
    var search = Launch("search", rows, Start);
    Console.Out.WriteLine(search);
    Console.Out.WriteLine(Launch("fixed", rows, Number(search.Split(',')[2])));
}

static string Launch(string method, int rows, double lengthScale)
{
    string[] arguments = [method, rows.ToString(CultureInfo.InvariantCulture),
        lengthScale.ToString("R", CultureInfo.InvariantCulture)];
    using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments)
    {
        RedirectStandardOutput = true,
    })!;
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0 ? output.TrimEnd() : throw new InvalidOperationException($"{method} {rows} failed.");
}

static string Measure(string method, int rows, double lengthScale)
{
    var kernel = Kernels.SquaredExponential(variance: 1, lengthScale: lengthScale);
    Func<Tensor<double>, double[], ExactGaussianProcessModel> fit = method == "search"
        ? (x, y) => GaussianProcessRegressors.EstimatedLengthScale(kernel, Noise).Fit(x, y)
        : (x, y) => GaussianProcessRegressors.Exact(kernel, Noise).Fit(x, y);

    // Read memory before the warm-up, whose garbage would hide it.
    var (features, targets) = Data(rows);
    var before = Peak();
    var first = fit(features, targets);
    var memory = Peak() - before;

    // Compile the code on a small problem, and give the runtime time to optimize it.
    var (smallX, smallY) = Data(100);
    var warm = Stopwatch.StartNew();
    while (warm.ElapsedMilliseconds < 1000)
    {
        fit(smallX, smallY);
    }

    var times = new double[5];
    for (var i = 0; i < times.Length; i++)
    {
        GC.Collect();
        var start = Stopwatch.GetTimestamp();
        fit(features, targets);
        times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    Array.Sort(times);
    var estimate = first.LengthScaleEstimate;
    var length = estimate?.LengthScale ?? lengthScale;
    return string.Create(CultureInfo.InvariantCulture,
        $"{rows},{method},{length:R},{estimate?.Converged},{estimate?.Factorizations ?? 1},{times[2]:F1}," +
        $"{memory / 1048576.0:F0}");
}

static long Peak()
{
    using var process = Process.GetCurrentProcess();
    return process.PeakWorkingSet64;
}

static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

// A smooth surface over a square with sides of 10, read with noise of the variance that the fit assumes.
static (Tensor<double> Features, double[] Targets) Data(int rows)
{
    var random = new Philox(1496);
    var features = new double[2 * rows];
    var targets = new double[rows];
    for (var i = 0; i < rows; i++)
    {
        var (a, b) = (10 * random.NextDouble(), 10 * random.NextDouble());
        (features[2 * i], features[2 * i + 1]) = (a, b);
        var radius = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble()));
        var error = radius * Math.Cos(2 * Math.PI * random.NextDouble());
        targets[i] = Math.Sin(a) + 0.5 * Math.Cos(0.7 * b) + Math.Sqrt(Noise) * error;
    }

    return (Tensor.Create(features, [rows, 2]), targets);
}
