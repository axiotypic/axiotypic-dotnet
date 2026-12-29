// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Trees;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning.Benchmarks;

// A fresh process per implementation lets the OS measure peak resident memory, including native allocations.
internal static class TreeComparison
{
    private const int Rows = 2_400_000;
    private const int Columns = 48;
    private const int Workers = 8;
    private const int Leaves = 31;
    private const int Depth = 8;
    private const int MinimumRows = 20;

    internal static void Run(string[] args)
    {
        if (args is not ["--tree", "managed" or "lightgbm"] and not ["--tree", "managed" or "lightgbm", "--repeat"])
        {
            throw new ArgumentException("Use --tree managed|lightgbm [--repeat].", nameof(args));
        }

        var data = new double[Rows * Columns];
        var targets = new double[Rows];
        var labels = new float[Rows];
        Generate(data, targets, labels);
        var features = Tensor.Create(data, [Rows, Columns]);
        var options = new FitOptions { MaxDegreeOfParallelism = Workers, Seed = 42 };
        var plan = TreeRegressors.RegressionTree(Leaves, Depth, MinimumRows);
        var parameters = string.Create(CultureInfo.InvariantCulture,
            $"objective=regression learning_rate=1 num_threads={Workers} num_leaves={Leaves} max_depth={Depth} " +
            $"min_data_in_leaf={MinimumRows} max_bin=255 min_data_in_bin=1 bin_construct_sample_cnt=65536 " +
            $"seed=42 force_col_wise=true verbosity=-1");
        var predictions = new double[Rows];
        var iterations = args.Length == 3 ? 6 : 1;
        for (var i = 0; i < iterations; i++)
        {
            TimeSpan elapsed;
            int leaves;
            if (args[1] == "managed")
            {
                var start = Stopwatch.GetTimestamp();
                var model = plan.Fit(features, targets, options);
                elapsed = Stopwatch.GetElapsedTime(start);
                leaves = model.LeafCount;
                model.PredictInto(features.AsReadOnlyTensorSpan(), predictions);
            }
            else
            {
                (elapsed, leaves) = LightGbm.Fit(data, labels, Columns, parameters, predictions);
            }

            var error = Metrics.RootMeanSquaredError(targets, predictions);
            if (leaves != Leaves || !double.IsFinite(error) || error >= 1)
            {
                throw new InvalidOperationException($"Unexpected fit: {leaves} leaves, RMSE {error}.");
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{args[1]} fit={i + 1} seconds={elapsed.TotalSeconds:F6} leaves={leaves} training_RMSE={error:F6}"));
        }

        GC.KeepAlive(features);
        GC.KeepAlive(labels);
    }

    private static void Generate(double[] data, double[] targets, float[] labels)
    {
        var random = new Philox(42);
        for (var row = 0; row < Rows; row++)
        {
            var x = data.AsSpan(row * Columns, Columns);
            for (var column = 0; column < Columns; column++)
            {
                var bits = random.NextUInt64();
                x[column] = (bits & 31) == 0 ? double.NaN : (bits >> 11) * (1.0 / (1L << 53));
            }

            // LightGBM stores labels as floats. Round once so both trees get exactly the same response.
            var signal = (x[0] < 0.4 ? 3 : 0) + (x[1] > 0.7 ? 2 : 0) + (double.IsNaN(x[2]) ? 2 : 0);
            labels[row] = (float)(signal + (double.IsNaN(x[3]) ? 0 : x[3]) + (0.2 * random.NextDouble()));
            targets[row] = labels[row];
        }
    }
}
