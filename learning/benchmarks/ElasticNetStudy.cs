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

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["cost", var shape, var model, var share])
{
    Cost.Measure(shape, model, double.Parse(share, CultureInfo.InvariantCulture));
}
else if (args is ["cost"])
{
    Cost.MeasureAll();
}
else
{
    Accuracy.Compare();
}

// Compares held-out errors on 20 simulated sets of 100 rows and 200 columns. The columns come in 40 blocks of five, with a
// correlation of 0.9 within a block. One column in each of the first ten blocks has a slope of 1 or −1. The others have none.
internal static class Accuracy
{
    private const int Sets = 20;
    private const int Signals = 10;

    internal static void Compare()
    {
        double[] penalties = [0.01, 0.03, 0.1, 0.3, 1, 3, 10, 30, 100, 300, 1000, 3000];
        (string Name, double[] Ratios)[] plans = [("ratio 0.5", [0.5]), ("lasso", [1]), ("both ratios", [0.5, 1])];
        var errors = new Dictionary<string, double[]>();
        var slopes = new Dictionary<string, double[]>();
        void Record(string name, int set, double error, double count)
        {
            errors.TryAdd(name, new double[Sets]);
            slopes.TryAdd(name, new double[Sets]);
            (errors[name][set], slopes[name][set]) = (error, count);
        }

        Console.Out.WriteLine("set  plan         RMSE   nonzero  true ones  penalty  ratio");
        for (var set = 0; set < Sets; set++)
        {
            // The limits that this study checks came from the same generator and seeds, so do not change it.
            var random = new Random(1502 + set);
            var (x, y) = Data.Draw(random, 100, 200, 0.9, Signals);
            var (testX, testY) = Data.Draw(random, 5000, 200, 0.9, Signals);
            var options = new FitOptions { Seed = (ulong)set, MaxDegreeOfParallelism = 4 };
            var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
            void Report(string name, double[] predictions, ReadOnlySpan<double> found, string setting)
            {
                var error = Metrics.RootMeanSquaredError(testY, predictions);
                var (nonzero, right) = (0, 0);
                for (var j = 0; j < found.Length; j++)
                {
                    nonzero += found[j] != 0 ? 1 : 0;
                    right += found[j] != 0 && Data.Slope(j, Signals) != 0 ? 1 : 0;
                }

                Record(name, set, error, nonzero);
                Console.Out.WriteLine($"{set,3}  {name,-11}  {error:F3}  {nonzero,7}  {right,9}  {setting}");
            }

            Report("mean", Regressors.Mean().Fit(x, y).Predict(testX), [], "");
            var ridge = Validation.SelectBest(scores, SearchSpace.Grid<double>(penalties),
                penalty => Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty)), x, y, Splits.KFold(5),
                options);
            Report("ridge", ridge.Result.Model.Predict(testX), ridge.Result.Model.Model.Slopes,
                $"{ridge.Settings[ridge.Result.BestIndex],7}");
            foreach (var (name, ratios) in plans)
            {
                var grid = SearchSpace.Grid<double>(penalties).Cross(ratios, (penalty, ratio) => (penalty, ratio));
                var net = Validation.SelectBest(scores, grid, setting => Pipeline.Start(Transforms.Standardize())
                    .Then(Regressors.ElasticNet(setting.penalty, setting.ratio)), x, y, Splits.KFold(5), options);
                var (best, share) = net.Settings[net.Result.BestIndex];
                Report(name, net.Result.Model.Predict(testX), net.Result.Model.Model.Slopes, $"{best,7}  {share}");
            }

            Report("true slopes", Data.Exact(testX, Signals),
                [.. Enumerable.Range(0, 200).Select(j => Data.Slope(j, Signals))], "");
        }

        Console.Out.WriteLine();
        Console.Out.WriteLine("plan         median RMSE  median nonzero  better than ridge");
        foreach (var (name, values) in errors)
        {
            var better = values.Zip(errors["ridge"], (error, other) => error < other).Count(wins => wins);
            Console.Out.WriteLine($"{name,-11}  {Data.Median(values),11:F3}  {Data.Median(slopes[name]),14:F1}  {better,2} of {Sets}");
        }
    }
}

// Measures the time, the allocated bytes and the peak memory of single fits. Each case has its own process.
internal static class Cost
{
    internal static void MeasureAll()
    {
        Console.Out.WriteLine("rows x columns  model  penalty/max  iterations  nonzero  median ms  allocated MiB  peak MiB  data MiB");
        foreach (var shape in (string[])["100x200", "1000x50", "2000x500", "100000x20", "500x4000", "50x20000"])
        {
            // Ridge has one result without iterations. It forms a system with a row for each column, so leave out wide data.
            string[] cases = [.. (string[])["lasso 0.1", "lasso 0.01", "net 0.1", "net 0.01"],
                .. shape is "500x4000" or "50x20000" ? (string[])[] : ["ridge 0.1"]];
            foreach (var words in cases.Select(name => name.Split(' ')))
            {
                using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["cost", shape, .. words]))!;
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException($"The case {shape} {string.Join(' ', words)} failed.");
                }
            }
        }
    }

    internal static void Measure(string shape, string name, double share)
    {
        // Compile the code on small data first.
        for (var i = 0; i < 200; i++)
        {
            Fit(name, Data.Draw(new Random(i), 20, i % 2 == 0 ? 10 : 30, 0.9, 2), 1);
        }

        int[] size = [.. shape.Split('x').Select(int.Parse)];
        var data = Data.Draw(new Random(1502), size[0], size[1], 0.9, 4);
        var penalty = share * Largest(data);
        GC.Collect();

        // Linux starts the peak again from the memory in use now. Without this, a peak from drawing the data can hide the fit's.
        File.WriteAllText("/proc/self/clear_refs", "5");
        using var process = Process.GetCurrentProcess();
        var before = process.WorkingSet64;
        var bytes = GC.GetTotalAllocatedBytes(precise: true);
        var (iterations, nonzero) = Fit(name, data, penalty);
        bytes = GC.GetTotalAllocatedBytes(precise: true) - bytes;
        process.Refresh();
        var peak = process.PeakWorkingSet64 - before;

        var times = new List<double>();
        var total = Stopwatch.StartNew();
        while (times.Count < 5 || (times.Count < 50 && total.Elapsed.TotalSeconds < 1))
        {
            var watch = Stopwatch.StartNew();
            Fit(name, data, penalty);
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        const double Mebibyte = 1 << 20;
        Console.Out.WriteLine(
            $"{shape,-14}  {name,-5}  {share,11}  {iterations,10}  {nonzero,7}  {Data.Median([.. times]),9:F2}  " +
            $"{bytes / Mebibyte,13:F2}  {peak / Mebibyte,8:F1}  {data.X.FlattenedLength * 8 / Mebibyte,8:F2}");
    }

    private static (int Iterations, int Nonzero) Fit(string name, (Tensor<double> X, double[] Y) data, double penalty)
    {
        if (name == "ridge")
        {
            return (0, Count(Regressors.Ridge(penalty).Fit(data.X, data.Y).Slopes));
        }

        var model = Regressors.ElasticNet(penalty, name == "lasso" ? 1 : 0.5).Fit(data.X, data.Y);
        return (model.Iterations, Count(model.Slopes));
    }

    private static int Count(ReadOnlySpan<double> slopes) => slopes.Length - slopes.Count(0.0);

    // From this penalty on, the lasso sets every slope to zero.
    private static double Largest((Tensor<double> X, double[] Y) data)
    {
        var mean = data.Y.Average();
        var products = new double[data.X.Lengths[1]];
        for (var i = 0; i < data.Y.Length; i++)
        {
            for (var j = 0; j < products.Length; j++)
            {
                products[j] += data.X[i, j] * (data.Y[i] - mean);
            }
        }

        return products.Max(Math.Abs);
    }
}

internal static class Data
{
    private const int Block = 5;

    internal static double Slope(int column, int signals) =>
        column % Block == 0 && column / Block < signals ? (column / Block % 2 == 0 ? 1 : -1) : 0;

    internal static (Tensor<double> X, double[] Y) Draw(Random random, int rows, int columns, double correlation, int signals)
    {
        var x = new double[rows * columns];
        var y = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            var row = x.AsSpan(i * columns, columns);
            var shared = 0.0;
            for (var j = 0; j < columns; j++)
            {
                shared = j % Block == 0 ? Normal(random) : shared;
                row[j] = Math.Sqrt(correlation) * shared + Math.Sqrt(1 - correlation) * Normal(random);
            }

            y[i] = 5 + Normal(random);
            for (var j = 0; j < columns; j++)
            {
                y[i] += Slope(j, signals) * row[j];
            }
        }

        return (Tensor.Create(x, [rows, columns]), y);
    }

    internal static double[] Exact(Tensor<double> x, int signals) => [.. Enumerable.Range(0, (int)x.Lengths[0]).Select(
        i => 5 + Enumerable.Range(0, (int)x.Lengths[1]).Sum(j => Slope(j, signals) * x[i, j]))];

    internal static double Median(double[] values)
    {
        double[] sorted = [.. values.Order()];
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

#pragma warning disable CA5394 // The data are made up, and the limits that the study checks came from this generator.
    private static double Normal(Random random) =>
        Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
#pragma warning restore CA5394
}
