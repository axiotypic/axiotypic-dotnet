// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.MachineLearning.Trees;

namespace Axiotypic.MachineLearning.Benchmarks;

// Trains boosted trees on tens of millions of rows. Every value follows from its row and column alone, so the managed fit can
// take the data by column and LightGBM by blocks of rows, and neither needs the whole matrix. Use a fresh process for each run,
// because the peak memory is that of the process.
internal static class LargeTreeComparison
{
    private const int Numbers = 6;
    private const int Columns = 48;
    private const int Leaves = 31;
    private const int MinimumRows = 100;
    private const int SampledRows = 65_536;
    private const int BlockRows = 1 << 18;
    private const double LearningRate = 0.1;

    internal static void Run(string[] args)
    {
        if (args.Length != 5 || args[1] is not ("managed" or "lightgbm" or "folds")
            || !int.TryParse(args[2], CultureInfo.InvariantCulture, out var rows)
            || !int.TryParse(args[3], CultureInfo.InvariantCulture, out var trees)
            || !int.TryParse(args[4], CultureInfo.InvariantCulture, out var workers))
        {
            throw new ArgumentException("Use --large-trees managed|lightgbm|folds <rows> <trees> <workers>.", nameof(args));
        }

        var labels = new double[rows];
        Parallel.For(0, Blocks(rows), block =>
        {
            for (var row = block * BlockRows; row < Math.Min(rows, (block + 1) * BlockRows); row++)
            {
                labels[row] = Label(row);
            }
        });
        switch (args[1])
        {
            case "managed":
                FitManaged(labels, trees, workers);
                break;
            case "folds":
                Validate(labels, trees, workers);
                break;
            default:
                FitLightGbm(labels, trees, workers);
                break;
        }

        using var process = Process.GetCurrentProcess();
        Print($"{args[1]} rows={rows} trees={trees} workers={workers}");
        Print($"peak_working_set_MiB={process.PeakWorkingSet64 >> 20} peak_private_MiB={process.PeakPagedMemorySize64 >> 20}");
        GC.KeepAlive(labels);
    }

    private static void FitManaged(double[] labels, int trees, int workers)
    {
        var table = BuildTable(labels.Length, workers);
        var progress = new BoostingProgress();
        var start = Stopwatch.GetTimestamp();
        var model = Plan(trees).FitTable(table, labels, progress: progress,
            options: new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers });
        var elapsed = Stopwatch.GetElapsedTime(start);
        Print($"fit_seconds={elapsed.TotalSeconds:F3} splits={model.SplitCounts.ToArray().Sum()}");
        PrintLoss(labels, block => model.PredictProbabilities(System.Numerics.Tensors.Tensor.Create(
            Array.ConvertAll(block, value => (double)value), [block.Length / Columns, Columns])));
    }

    private static void Validate(double[] labels, int trees, int workers)
    {
        var table = BuildTable(labels.Length, workers);
        using var process = Process.GetCurrentProcess();
        Print($"before_folds_working_set_MiB={process.WorkingSet64 >> 20}");
        var start = Stopwatch.GetTimestamp();
        var result = Plan(trees).CrossValidateTable(new ValidationScores(ValidationScore.LogLoss), table, labels, Splits.KFold(5),
            new FitOptions { Seed = 42, MaxDegreeOfParallelism = workers });
        Print($"folds_seconds={Stopwatch.GetElapsedTime(start).TotalSeconds:F3} log_loss={result.PooledScore:F6}");
    }

    private static BoostedTreesClassifier Plan(int trees) => TreeClassifiers.BoostedTrees(trees, LearningRate,
        tree: TreeRegressors.RegressionTree(Leaves, minRowsPerLeaf: MinimumRows,
            categories: new CategoryColumns(Enumerable.Range(Numbers, Columns - Numbers))));

    // The time leaves out making the values.
    private static BinnedTable BuildTable(int rows, int workers)
    {
        var elapsed = TimeSpan.Zero;
        var builder = new BinnedTableBuilder(rows, workers);
        var numbers = new float[rows];
        for (var column = 0; column < Numbers; column++)
        {
            Fill(numbers, column, Value);
            var start = Stopwatch.GetTimestamp();
            builder.AddNumbers<float>(numbers);
            elapsed += Stopwatch.GetElapsedTime(start);
        }

        numbers = null;
        var codes = new short[rows];
        for (var column = Numbers; column < Columns; column++)
        {
            Fill(codes, column, (row, c) => float.IsNaN(Value(row, c)) ? (short)-1 : (short)Value(row, c));
            var start = Stopwatch.GetTimestamp();
            builder.AddCategories<short>(codes);
            elapsed += Stopwatch.GetElapsedTime(start);
        }

        Print($"bin_seconds={elapsed.TotalSeconds:F3}");
        return builder.Build();
    }

    private static void FitLightGbm(double[] labels, int trees, int workers)
    {
        var parameters = string.Create(CultureInfo.InvariantCulture,
            $"objective=binary learning_rate={LearningRate} num_threads={workers} num_leaves={Leaves} max_depth=-1 "
            + $"min_data_in_leaf={MinimumRows} max_bin=255 bin_construct_sample_cnt={SampledRows} seed=42 force_col_wise=true "
            + $"verbosity=-1 categorical_feature={string.Join(',', Enumerable.Range(Numbers, Columns - Numbers))}");
        var rows = labels.Length;
        var sample = Enumerable.Range(0, Columns).Select(column => Enumerable.Range(0, Math.Min(rows, SampledRows))
            .Select(i => (double)Value((int)((long)i * rows / Math.Min(rows, SampledRows)), column)).ToArray()).ToArray();
        using var fit = new LightGbmFit(sample, rows, parameters);
        for (var start = 0; start < rows; start += BlockRows)
        {
            fit.AddRows(MakeRows(start, Math.Min(BlockRows, rows - start)), start);
        }

        fit.SetLabels(Array.ConvertAll(labels, label => (float)label));
        Print($"bin_seconds={fit.Elapsed.TotalSeconds:F3}");
        fit.Train(trees);
        Print($"fit_seconds={fit.Elapsed.TotalSeconds:F3} splits={fit.CountSplits()}");
        PrintLoss(labels, fit.Predict);
    }

    // Checks that both fits learned about the same, on the first rows of the training data.
    private static void PrintLoss(double[] labels, Func<float[], double[]> predict)
    {
        var count = Math.Min(BlockRows, labels.Length);
        Print($"training_log_loss={Metrics.LogLoss(labels.AsSpan(0, count), predict(MakeRows(0, count))):F6}");
    }

    private static int Blocks(int rows) => (rows + BlockRows - 1) / BlockRows;

    private static void Fill<T>(T[] values, int column, Func<int, int, T> make) => Parallel.For(0, Blocks(values.Length), block =>
    {
        for (var row = block * BlockRows; row < Math.Min(values.Length, (block + 1) * BlockRows); row++)
        {
            values[row] = make(row, column);
        }
    });

    private static float[] MakeRows(int start, int count)
    {
        var block = new float[count * Columns];
        Parallel.For(0, count, i =>
        {
            for (var column = 0; column < Columns; column++)
            {
                block[(i * Columns) + column] = Value(start + i, column);
            }
        });
        return block;
    }

    // The first columns hold numbers, and the others from 3 to 62 categories each, with the lower codes more often. One value in
    // 32 is missing.
    private static float Value(int row, int column)
    {
        var bits = Mix(((ulong)row * Columns) + (ulong)column);
        if ((bits & 31) == 0)
        {
            return float.NaN;
        }

        var share = (bits >> 11) * (1.0 / (1L << 53));
        return column < Numbers ? (float)share : (float)Math.Floor(share * share * (2 + ((column * 17) % 61)));
    }

    // About one row in 17 is positive.
    private static double Label(int row)
    {
        var score = -4.2 + Number(Value(row, 0)) + (Value(row, 1) > 0.7f ? 0.8 : 0) + ((int)Number(Value(row, 7)) % 3 == 1 ? 0.9 : 0)
            + ((int)Number(Value(row, 20)) % 4 == 2 ? 0.7 : 0) + (float.IsNaN(Value(row, 30)) ? 1 : 0);
        var draw = (Mix(~(ulong)row) >> 11) * (1.0 / (1L << 53));
        return draw < 1 / (1 + Math.Exp(-score)) ? 1 : 0;

        static double Number(float value) => float.IsNaN(value) ? 0 : value;
    }

    // The mixer of SplitMix64, https://prng.di.unimi.it/splitmix64.c
    private static ulong Mix(ulong value)
    {
        unchecked
        {
            value = (value + 1) * 0x9e3779b97f4a7c15;
            value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9;
            value = (value ^ (value >> 27)) * 0x94d049bb133111eb;
            return value ^ (value >> 31);
        }
    }

    private static void Print(FormattableString text) => Console.WriteLine(text.ToString(CultureInfo.InvariantCulture));
}
