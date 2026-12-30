// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Compares splits on categories with those of LightGBM. See <c>ReferenceValues/README.md</c>.</summary>
public sealed class CategorySplitReferenceTests
{
    // Set before the first comparison: how far our mean held-out log loss over the seeds can be above that of LightGBM, as a
    // share of it. Do not change either number after a comparison.
    private const double LogLossMargin = 0.01;
    private const int LeastSeeds = 20;

    private const int HeldOutRows = 20_000;
    private const int Categories = 40;
    private const int Columns = 3;

    private static readonly JsonElement s_reference = ReferenceFile.Load("categories.json");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The means of these scores are easy to check by hand. The limit for a peer mean of 0.5 is 0.505.
    [Theory]
    [InlineData(20, 0.5, true)]
    [InlineData(20, 0.4, true)]
    [InlineData(20, 0.50499, true)]
    [InlineData(20, 0.50501, false)]
    [InlineData(20, double.NaN, false)]
    [InlineData(19, 0.4, false)]
    public void TheMeanLogLossCanBeAtMostOnePercentAboveThatOfLightGbm(int seeds, double mean, bool passes)
    {
        // The scores of single seeds can be further apart. Only the means count.
        double[] ours = [.. Enumerable.Range(0, seeds).Select(seed => mean + (seed == 0 ? 0.1 : seed == 1 ? -0.1 : 0))];
        double[] peer = [.. Enumerable.Repeat(0.5, seeds)];
        Assert.Equal(passes, IsCloseEnough(ours, peer));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData("2,000 rows", 2_000)]
    [InlineData("20,000 rows", 20_000)]
    public void TheHeldOutLogLossIsCloseToThatOfLightGbm(string name, int rows)
    {
        var peer = ReferenceFile.Doubles(ReferenceFile.Find(s_reference.GetProperty("held_out_log_loss"), name)
            .GetProperty("log_loss"));

        // Both programs keep their defaults for categories.
        var plan = MakePlan(new CategoryColumns([0]));
        var numbersOnly = MakePlan(null);
        var (ours, numbers, constant) = (new double[peer.Length], new double[peer.Length], new double[peer.Length]);
        Parallel.For(0, peer.Length, new ParallelOptions { CancellationToken = Token }, seed =>
        {
            var (x, y) = MakeData((ulong)seed, rows + HeldOutRows);
            var (training, heldOut) = (Matrix(x[..(rows * Columns)]), Matrix(x[(rows * Columns)..]));
            var labels = y[rows..];
            ours[seed] = Metrics.LogLoss(labels, plan.Fit(training, y[..rows], cancellationToken: Token)
                .PredictProbabilities(heldOut));
            numbers[seed] = Metrics.LogLoss(labels, numbersOnly.Fit(training, y[..rows], cancellationToken: Token)
                .PredictProbabilities(heldOut));
            var share = y[..rows].Average();
            constant[seed] = Metrics.LogLoss(labels, [.. labels.Select(_ => share)]);
        });
        double[] differences = [.. ours.Zip(peer, (a, b) => a - b)];
        var mean = differences.Average();
        var deviation = Math.Sqrt(differences.Sum(value => (value - mean) * (value - mean)) / (differences.Length - 1));
        var report = $"{name}: log loss {ours.Average()} and {peer.Average()} for LightGBM. The difference is {mean}, or "
            + $"{mean / peer.Average():P2}, from {differences.Min()} to {differences.Max()} with a standard deviation of {deviation} "
            + $"and a standard error of {deviation / Math.Sqrt(differences.Length)}. Categories as numbers {numbers.Average()}, "
            + $"constant {constant.Average()}.";
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.True(IsCloseEnough(ours, peer), report);

        // The test must be able to fail. With 2,000 rows it cannot tell these models apart, as the README explains.
        if (rows == 20_000)
        {
            Assert.False(IsCloseEnough(numbers, peer), report);
            Assert.False(IsCloseEnough(constant, peer), report);
        }

        static BoostedTreesClassifier MakePlan(CategoryColumns? categories) => TreeClassifiers.BoostedTrees(100, 0.1,
            tree: TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 20, categories: categories));
    }

    // Each array has one held-out log loss for each seed.
    internal static bool IsCloseEnough(double[] ours, double[] peer) =>
        ours.Length >= LeastSeeds && ours.Length == peer.Length && ours.Average() <= peer.Average() * (1 + LogLossMargin);

    private static Tensor<double> Matrix(double[] values) => Tensor.Create(values, [values.Length / Columns, Columns]);

    // Draws the numbers in the same order as categories.py.
    private static (double[] X, double[] Y) MakeData(ulong seed, int rows)
    {
        var random = new Philox(seed);
        var effects = new (double Share, double Direction)[Categories];
        foreach (ref var effect in effects.AsSpan())
        {
            effect = (random.NextDouble(), random.NextDouble());
        }

        var x = new double[rows * Columns];
        var y = new double[rows];
        Span<double> draws = stackalloc double[5];
        for (var i = 0; i < rows; i++)
        {
            foreach (ref var draw in draws)
            {
                draw = random.NextDouble();
            }

            var category = (int)Math.Floor(Categories * (draws[0] * draws[0]));
            var (share, direction) = effects[category];
            var number = direction < 0.5 ? 1 - draws[1] : draws[1];
            var probability = 0.1 + (0.4 * share) + (0.3 * number) + (0.1 * draws[2]);
            x[i * Columns] = draws[3] < 0.05 ? double.NaN : category;
            x[(i * Columns) + 1] = draws[1];
            x[(i * Columns) + 2] = draws[2];
            y[i] = draws[4] < probability ? 1 : 0;
        }

        if (seed == 0)
        {
            // Both languages made the same numbers.
            Assert.Equal(s_reference.GetProperty("first_rows").EnumerateArray().SelectMany(row => row.EnumerateArray())
                .Select(value => value.ValueKind == JsonValueKind.Null ? double.NaN : value.GetDouble()),
                Enumerable.Range(0, 40).SelectMany(row => (double[])[.. x.AsSpan(row * Columns, Columns), y[row]]));
        }

        return (x, y);
    }
}
