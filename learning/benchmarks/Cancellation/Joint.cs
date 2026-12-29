#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.GaussianProcesses/Axiotypic.MachineLearning.GaussianProcesses.csproj
#:property IsPackable=false
#:property PublishAot=false

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Statistics.GaussianProcesses;

if (args is not [("before" or "after" or "before-stop" or "after-stop"), var directory])
{
    throw new ArgumentException("Usage: Joint.cs <before|after|before-stop|after-stop> <results directory>");
}

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Directory.CreateDirectory(directory);
var stops = args[0].EndsWith("-stop", StringComparison.Ordinal);
using var output = File.CreateText(Path.Combine(directory, args[0] + ".csv"));
output.WriteLine("kernels,rows,noisy,token,run,ms,bytes,pairs");
foreach (var count in stops ? new[] { 3 } : new[] { 3, 1 })
{
    double[] ranges = count == 1 ? [1.9115] : [0.5, 1.9115, 6];
    double[] masses = count == 1 ? [1] : [0.2, 0.5, 0.3];
    var trend = LinearTrend.Independent([1, 0.25, 0], [2, 0.5, 0.25]);
    var model = GaussianProcessRegressors.UnknownScale([.. ranges.Select(r => Kernels.Exponential(1, r))],
        masses, 0.1, new VarianceScalePrior(3, 1), trend)
        .Fit(Tensor.Create<double>([0, 3, 4, 0, 4, 3, 1, 1, 6, 2], [5, 2]), [0.7, 3.1, 2.2, 1.4, 4.5]);
    foreach (var rows in new[] { 8, 128, 512 })
    {
        var data = Enumerable.Range(0, rows * 2).Select(i => (i % 167) / 20.0).ToArray();
        var queries = Tensor.Create(data, [rows, 2]);
        foreach (var noisy in new[] { false, true })
        {
            var path = Path.Combine(directory, $"{count}-{rows}-{noisy}.bin");
            JointStudentTPrediction Predict(CancellationToken token) => noisy
                ? model.PredictJointObservations(queries, token) : model.PredictJointLatent(queries, token);

            if (stops)
            {
                var pairs = Stop(Predict, path, args[0] == "after-stop");
                if (pairs != (args[0] == "after-stop" ? 0 : rows * (rows + 1) / 2))
                {
                    throw new InvalidOperationException($"Unexpected work after cancellation: {pairs} pairs.");
                }

                output.WriteLine($"{count},{rows},{noisy},stop,1,,,{pairs}");
                Check(Predict(default), path, false);
                continue;
            }

            using var source = new CancellationTokenSource();
            for (var run = 0; run <= 6; run++)
            {
                foreach (var live in new[] { run % 2 == 0, run % 2 != 0 })
                {
                    var token = live ? source.Token : default;
                    var bytes = GC.GetAllocatedBytesForCurrentThread();
                    var start = Stopwatch.GetTimestamp();
                    var prediction = Predict(token);
                    var elapsed = Stopwatch.GetElapsedTime(start);
                    bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                    Check(prediction, path, args[0] == "before" && run == 0 && live);
                    if (run > 0)
                    {
                        output.WriteLine($"{count},{rows},{noisy},{live},{run},{elapsed.TotalMilliseconds},{bytes},");
                    }
                }
            }
        }
    }
}

static int Stop(Func<CancellationToken, JointStudentTPrediction> predict, string path, bool expectCancellation)
{
    using var source = new CancellationTokenSource();
    var pairs = 0;
    AppContext.SetData("Joint.Start", (Action)source.Cancel);
    AppContext.SetData("Joint.Pair", (Action)(() => pairs++));
    try
    {
        var prediction = predict(source.Token);
        if (expectCancellation || !source.IsCancellationRequested)
        {
            throw new InvalidOperationException("Unexpected completed prediction.");
        }

        Check(prediction, path, false);
    }
    catch (OperationCanceledException error) when (expectCancellation && error.CancellationToken == source.Token
        && source.IsCancellationRequested)
    {
    }
    finally
    {
        AppContext.SetData("Joint.Start", null);
        AppContext.SetData("Joint.Pair", null);
    }

    return pairs;
}

static void Check(JointStudentTPrediction prediction, string path, bool save)
{
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    writer.Write(prediction.ClampedVarianceCount);
    foreach (var mean in prediction.Mean)
    {
        writer.Write(mean);
    }

    for (var i = 0; i < prediction.Mean.Length; i++)
    {
        for (var j = 0; j < prediction.Mean.Length; j++)
        {
            var value = prediction.Covariance[i, j];
            if (value != prediction.Covariance[j, i])
            {
                throw new InvalidOperationException("Asymmetric covariance.");
            }

            writer.Write(value);
        }
    }

    var result = stream.ToArray();
    if (save)
    {
        File.WriteAllBytes(path, result);
    }
    else if (!result.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
    {
        throw new InvalidOperationException($"Different prediction for {path}.");
    }
}
