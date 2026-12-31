// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Compares boosted classification with LightGBM. See <c>ReferenceValues/README.md</c>.</summary>
public sealed class BoostedTreesClassificationReferenceTests
{
    private const int TrainingRows = 50_000;
    private const int HeldOutRows = 100_000;
    private const int RowsPerPositive = 1_000;
    private const int Columns = 6;
    private const int Draws = 18;

    // Set before the first comparison: how far our mean over the seeds can be on the wrong side of that of LightGBM, as a share
    // of it.
    private const double AveragePrecisionMargin = 0.05;
    private const double LogLossMargin = 0.01;

    private static readonly JsonElement s_reference = ReferenceFile.Load("classification.json");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The values without a penalty are those of the issue. The others follow by hand from S / (C + L2).
    [Theory]
    [InlineData("no penalty", -2, 2)]
    [InlineData("L2 penalty 1", -2.0 / 3, 2.0 / 3)]
    [InlineData("L1 penalty 0.25", -1.5, 1.5)]
    [InlineData("positive weight 3", -2.9013877113318902, 2.4319456220014430)]
    public void OneSmallTreePredictsTheAgreedValues(string name, double low, double high)
    {
        ArgumentNullException.ThrowIfNull(name);
        var peer = s_reference.GetProperty("small_trees").GetProperty(name);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2,
            l1Penalty: name.StartsWith("L1", StringComparison.Ordinal) ? 0.25 : 0,
            l2Penalty: name.StartsWith("L2", StringComparison.Ordinal) ? 1 : 0);
        var plan = TreeClassifiers.BoostedTrees(1, 1, name.StartsWith("positive", StringComparison.Ordinal) ? 3 : 1, tree: tree);
        var x = Column(1, 2, 3, 4);
        var model = plan.Fit(x, [0, 0, 1, 1], cancellationToken: Token);
        AssertClose([low, low, high, high], model.PredictLogOdds(x), 1e-14);
        AssertClose(ReferenceFile.Doubles(peer.GetProperty("log_odds")), model.PredictLogOdds(x), 1e-6);
        AssertClose(ReferenceFile.Doubles(peer.GetProperty("probabilities")), model.PredictProbabilities(x), 1e-6);
        if (name == "no penalty")
        {
            Assert.Equal([-2.0, -2, 2, 2], model.PredictLogOdds(x));
            AssertClose([0.119203, 0.119203, 0.880797, 0.880797], model.PredictProbabilities(x), 5e-7);
            Assert.Equal([0.0, 0, 1, 1], model.PredictLabels(x));
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData("all rows")]
    [InlineData("samples")]
    public void TheScoresForARareOutcomeAreCloseToThoseOfLightGbm(string name)
    {
        var peer = ReferenceFile.Find(s_reference.GetProperty("held_out_scores"), name);
        var peerPrecision = ReferenceFile.Doubles(peer.GetProperty("average_precision"));
        var peerLoss = ReferenceFile.Doubles(peer.GetProperty("log_loss"));
        var seeds = peerPrecision.Length;
        Assert.True(seeds >= 20);
        Assert.Equal(seeds, peerLoss.Length);
        var share = name == "samples" ? 0.8 : 1;
        var plan = TreeClassifiers.BoostedTrees(60, 0.1, tree: TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 100,
            l2Penalty: 1), rowShare: share, columnShare: share);
        var (precision, loss, constant) = (new double[seeds], new double[seeds], new double[seeds]);
        Parallel.For(0, seeds, new ParallelOptions { CancellationToken = Token }, seed =>
        {
            var (x, y) = MakeData((ulong)seed, TrainingRows + HeldOutRows, RowsPerPositive);
            var model = plan.Fit(Matrix(x[..(TrainingRows * Columns)]), y[..TrainingRows], new FitOptions { Seed = (ulong)seed },
                Token);
            var labels = y[TrainingRows..];
            var probabilities = model.PredictProbabilities(Matrix(x[(TrainingRows * Columns)..]));
            precision[seed] = Metrics.AveragePrecision(labels, probabilities);
            loss[seed] = Metrics.LogLoss(labels, probabilities);
            constant[seed] = Metrics.LogLoss(labels, [.. labels.Select(_ => 1.0 / RowsPerPositive)]);
        });
        var (least, most) = (peerPrecision.Average() * (1 - AveragePrecisionMargin), peerLoss.Average() * (1 + LogLossMargin));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{name}: average precision {precision.Average()} and {peerPrecision.Average()} for LightGBM, "
            + $"log loss {loss.Average()} and {peerLoss.Average()}, constant {constant.Average()}, standard errors of the "
            + $"differences {StandardError(precision, peerPrecision)} and {StandardError(loss, peerLoss)}");
        Assert.True(precision.Average() >= least, $"The mean average precision is {precision.Average()}, and the limit is {least}.");
        Assert.True(loss.Average() <= most, $"The mean log loss is {loss.Average()}, and the limit is {most}.");

        // The test must be able to fail. A model that learned nothing is outside both margins. Its average precision is the share
        // of positive rows.
        Assert.True(1.0 / RowsPerPositive < least);
        Assert.True(constant.Average() > most);
    }

    // LightGBM recorded these scores and says how many trees it kept. We replay them, whatever our own trees predict.
    [Fact]
    public void TheSameScoresStopTheFitAtTheSameTreeAsInLightGbm()
    {
        const int Patience = 10;
        var ends = new List<string>();
        foreach (var run in s_reference.GetProperty("early_stopping").EnumerateArray())
        {
            // LightGBM does not score the start, so give it a value that every tree beats.
            double[] losses = [double.PositiveInfinity, .. ReferenceFile.Doubles(run.GetProperty("log_loss"))];
            double[] precisions = [double.NegativeInfinity, .. ReferenceFile.Doubles(run.GetProperty("average_precision"))];
            var plan = TreeClassifiers.BoostedTrees(500).StopEarly(Splits.FromAssignments([-1, -1, 0]), Patience,
                [Replay("loss", losses, BestScore.Smallest), Replay("precision", precisions, BestScore.Largest)],
                stopOnAnyScore: true);
            var model = plan.Fit(Column(1, 2, 3), [0, 1, 1], cancellationToken: Token);
            var report = model.EarlyStopping!;
            Assert.Equal(run.GetProperty("best_trees").GetInt32(), model.TreeCount);
            Assert.Equal(losses, report.Scores[0]);
            Assert.Equal(precisions, report.Scores[1]);
            ends.Add(report.EndedBy!.Name);
        }

        // Each score ended at least one run.
        Assert.Contains("loss", ends);
        Assert.Contains("precision", ends);
    }

    private static ValidationScore Replay(string name, double[] values, BestScore best)
    {
        var next = 0;
        return new ValidationScore(name, (_, _) => values[next++], best);
    }

    private static double StandardError(double[] ours, double[] peer)
    {
        double[] differences = [.. ours.Zip(peer, (a, b) => a - b)];
        var mean = differences.Average();
        return Math.Sqrt(differences.Sum(value => (value - mean) * (value - mean)) / (differences.Length - 1) / differences.Length);
    }

    private static Tensor<double> Matrix(double[] values) => Tensor.Create(values, [values.Length / Columns, Columns]);

    // Draws the numbers in the same order as classification.py.
    private static (double[] X, double[] Y) MakeData(ulong seed, int rows, int rowsPerPositive)
    {
        var random = new Philox(seed);
        var x = new double[rows * Columns];
        var y = new double[rows];
        Span<double> draws = stackalloc double[Draws];
        for (var i = 0; i < rows; i++)
        {
            foreach (ref var draw in draws)
            {
                draw = random.NextDouble();
            }

            var row = x.AsSpan(i * Columns, Columns);
            if (i % rowsPerPositive == 0)
            {
                y[i] = 1;
                row[0] = TensorPrimitives.Max<double>(draws[..6]);
                row[1] = TensorPrimitives.Max<double>(draws[6..9]);
                row[2] = TensorPrimitives.Min<double>(draws[9..12]);
                row[3] = draws[15] > 0.5 ? TensorPrimitives.Max<double>(draws[12..15]) : TensorPrimitives.Min<double>(draws[12..15]);
            }
            else
            {
                (row[0], row[1], row[2], row[3]) = (draws[0], draws[6], draws[9], draws[12]);
            }

            row[4] = draws[15];
            row[5] = draws[16];
            if (draws[17] < 0.125)
            {
                row[1] = double.NaN;
            }
        }

        if (seed == 0)
        {
            // Both languages made the same numbers.
            Assert.Equal(s_reference.GetProperty("last_rows").EnumerateArray().SelectMany(row => row.EnumerateArray())
                .Select(value => value.ValueKind == JsonValueKind.Null ? double.NaN : value.GetDouble()),
                x[(999 * Columns)..(1001 * Columns)]);
        }

        return (x, y);
    }
}
