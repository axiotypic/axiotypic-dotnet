// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Compares boosted trees with LightGBM. See <c>ReferenceValues/README.md</c>.</summary>
public sealed class BoostedTreesReferenceTests
{
    private const int Groups = 54;
    private const int TrainingGroups = 40;
    private const int RowsPerGroup = 4;
    private const int Columns = 8;

    // Set before the first comparison: the mean error over the seeds can be this share above that of LightGBM.
    private const double Margin = 0.02;

    private static readonly JsonElement s_reference = ReferenceFile.Load("boosting.json");

    // The values of the issue, which LightGBM gives too.
    [Theory]
    [InlineData("squared", 0, 10)]
    [InlineData("squared, L2 penalty 2", 2.5, 7.5)]
    [InlineData("squared, L1 penalty 2", 1, 9)]
    [InlineData("huber, threshold 1", 4, 6)]
    [InlineData("absolute", 0, 10)]
    public void OneSmallTreePredictsTheAgreedValues(string name, double low, double high)
    {
        ArgumentNullException.ThrowIfNull(name);
        var peer = s_reference.GetProperty("small_trees").GetProperty(name);
        Assert.Equal(low, peer.GetProperty("low").GetDouble(), 1e-12);
        Assert.Equal(high, peer.GetProperty("high").GetDouble(), 1e-12);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2,
            l1Penalty: name.Contains("L1", StringComparison.Ordinal) ? 2 : 0,
            l2Penalty: name.Contains("L2", StringComparison.Ordinal) ? 2 : 0);
        var loss = name switch
        {
            "absolute" => RegressionLoss.Absolute,
            "huber, threshold 1" => RegressionLoss.Huber(1),
            _ => RegressionLoss.Squared,
        };
        var x = Tensor.Create<double>([1, 2, 3, 4], [4, 1]);
        var model = TreeRegressors.BoostedTrees(1, 1, loss, tree).Fit(x, [0, 0, 10, 10],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([low, low, high, high], model.Predict(x));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData("regression, all rows")]
    [InlineData("huber, all rows")]
    [InlineData("huber, samples")]
    [InlineData("regression_l1, samples")]
    public void TheHeldOutErrorIsCloseToThatOfLightGbm(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var peer = ReferenceFile.Doubles(ReferenceFile.Find(s_reference.GetProperty("held_out_errors"), name)
            .GetProperty("errors"));
        Assert.True(peer.Length >= 20);
        var share = name.Contains("samples", StringComparison.Ordinal) ? 0.8 : 1;
        var tree = TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 10);
        var (ours, constant) = (new double[peer.Length], new double[peer.Length]);
        const int Training = TrainingGroups * RowsPerGroup;
        for (var seed = 0; seed < peer.Length; seed++)
        {
            var (x, y) = MakeData((ulong)seed);
            var trainingTargets = y[..Training];
            var loss = name.StartsWith("huber", StringComparison.Ordinal)
                ? RegressionLoss.Huber(RegressionLoss.GetHuberThreshold(trainingTargets).Value)
                : name.StartsWith("regression_l1", StringComparison.Ordinal) ? RegressionLoss.Absolute : RegressionLoss.Squared;
            var model = TreeRegressors.BoostedTrees(200, 0.05, loss, tree, share, share).Fit(
                Matrix(x[..(Training * Columns)]), trainingTargets, new FitOptions { Seed = (ulong)seed },
                TestContext.Current.CancellationToken);
            var heldOut = y[Training..];
            ours[seed] = Metrics.MeanAbsoluteError(heldOut, model.Predict(Matrix(x[(Training * Columns)..])));
            constant[seed] = Metrics.MeanAbsoluteError(heldOut, [.. heldOut.Select(_ => model.StartingValue)]);
        }

        var (mean, limit) = (ours.Average(), peer.Average() * (1 + Margin));
        TestContext.Current.TestOutputHelper?.WriteLine($"{name}: ours {mean}, LightGBM {peer.Average()}");
        Assert.True(mean <= limit, $"The mean error is {mean}, and the limit is {limit}.");

        // The test must be able to fail. A model that learned nothing is far outside the margin.
        Assert.True(constant.Average() > 1.3 * limit);
    }

    private static Tensor<double> Matrix(double[] values) => Tensor.Create(values, [values.Length / Columns, Columns]);

    // Draws the numbers in the same order as boosting.py.
    private static (double[] X, double[] Y) MakeData(ulong seed)
    {
        var random = new Philox(seed);
        var x = new double[Groups * RowsPerGroup * Columns];
        var y = new double[Groups * RowsPerGroup];
        for (var group = 0; group < Groups; group++)
        {
            double[] shared = [random.NextDouble(), random.NextDouble(), random.NextDouble()];
            var effect = random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5;
            for (var i = 0; i < RowsPerGroup; i++)
            {
                var index = (group * RowsPerGroup) + i;
                var row = x.AsSpan(index * Columns, Columns);
                shared.CopyTo(row);
                for (var column = shared.Length; column < Columns; column++)
                {
                    row[column] = random.NextDouble();
                }

                var noise = random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5;
                if (random.NextDouble() < 0.05)
                {
                    noise *= 12;
                }

                y[index] = (4 * row[0]) + (row[1] > 0.6 ? 3 : 0) + (2 * row[3] * row[4]) + effect + noise;
                if (random.NextDouble() < 0.125)
                {
                    row[3] = double.NaN;
                }
            }
        }

        if (seed == 0)
        {
            // Both languages made the same numbers.
            Assert.Equal(s_reference.GetProperty("last_row").EnumerateArray()
                .Select(value => value.ValueKind == JsonValueKind.Null ? double.NaN : value.GetDouble()), x[^Columns..]);
            Assert.Equal(s_reference.GetProperty("last_target").GetDouble(), y[^1], 1e-13);
        }

        return (x, y);
    }
}
