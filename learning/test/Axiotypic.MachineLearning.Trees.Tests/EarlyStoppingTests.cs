// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class EarlyStoppingTests
{
    private const int RowCount = 160;

    // Four rows of each group, not next to each other.
    private static readonly int[] s_groups = [.. Enumerable.Range(0, RowCount).Select(row => row % 40)];

    private static readonly FitOptions s_options = new() { Seed = 11 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoostedTreesRegressor Plan => TreeRegressors.BoostedTrees(300, 0.3, RegressionLoss.Huber(0.5),
        TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 3), rowShare: 0.7, columnShare: 0.7);

    [Fact]
    public void AFitKeepsTheNumberOfTreesWithTheBestScore()
    {
        var (x, y) = NoisyData();
        var model = Plan.StopEarly(Splits.GroupHoldout(0.25, s_groups), patience: 20,
            scores: [ValidationScore.MeanAbsoluteError, ValidationScore.RootMeanSquaredError]).Fit(x, y, s_options, Token);
        var report = model.EarlyStopping;
        Assert.NotNull(report);
        Assert.Equal(2, report.Scores.Count);
        var scores = report.Scores[0];
        Assert.Equal(scores.Count, report.Scores[1].Count);

        // The best is neither the first nor the last, and the fit went on for 20 more trees.
        Assert.InRange(model.TreeCount, 2, 279);
        Assert.Equal(model.TreeCount + 21, scores.Count);
        Assert.Equal(scores.Min(), scores[model.TreeCount]);
        Assert.Equal(model.TreeCount, scores.Index().First(item => item.Item == scores.Min()).Index);

        // Each score is that of a model with so many trees, fitted to the training rows alone.
        int[] heldOut = [.. report.HeldOutRows];
        int[] training = [.. Enumerable.Range(0, RowCount).Except(heldOut)];
        Assert.Empty(heldOut.Select(row => s_groups[row]).Intersect(training.Select(row => s_groups[row])));
        Assert.Equal(40, heldOut.Length);
        double[] heldOutTargets = [.. heldOut.Select(row => y[row])];
        foreach (var trees in new[] { 1, model.TreeCount, scores.Count - 1 })
        {
            var alone = TreeRegressors.BoostedTrees(trees, 0.3, Plan.Loss, Plan.Tree, 0.7, 0.7)
                .Fit(Rows(x, training), [.. training.Select(row => y[row])], s_options, Token);
            var predictions = alone.Predict(Rows(x, heldOut));
            AssertSameBits([Metrics.MeanAbsoluteError(heldOutTargets, predictions),
                Metrics.RootMeanSquaredError(heldOutTargets, predictions)], [scores[trees], report.Scores[1][trees]]);
            if (trees == model.TreeCount)
            {
                AssertSameModel(alone, model);
            }
        }
    }

    [Theory]
    [InlineData("absolute")]
    [InlineData("squared")]
    public void TheDefaultScoreStillRejectsAnErrorOutsideTheDoubleRange(string loss)
    {
        var plan = TreeRegressors.BoostedTrees(trees: 1, loss: Loss(loss)).StopEarly(Splits.FromAssignments([-1, -1, 0]));
        var x = Column(1, 2, 3);
        double[] y = [double.MaxValue, double.MaxValue, double.MinValue];
        Assert.Throws<OverflowException>(() => plan.Fit(x, y, s_options, Token));
        Assert.Throws<OverflowException>(() => plan.FitWeighted(x, y, [1, 1, 1], s_options, Token));
    }

    [Fact]
    public void AHeldOutRowCannotChangeATree()
    {
        var (x, y) = NoisyData();
        var plan = Plan.StopEarly(Splits.GroupHoldout(0.25, s_groups), patience: 300);
        var before = plan.Fit(x, y, s_options, Token);
        var changedX = Tensor.Create([.. Enumerable.Range(0, RowCount).SelectMany(row =>
            Enumerable.Range(0, 4).Select(column => x[row, column]))], x.Lengths);
        var changedY = (double[])y.Clone();
        foreach (var row in before.EarlyStopping!.HeldOutRows)
        {
            changedY[row] = 1000 - (50 * changedY[row]);
            changedX[row, 0] = double.NaN;
            changedX[row, 1] = 1e9;
        }

        var after = plan.Fit(changedX, changedY, s_options, Token);
        Assert.Equal(before.EarlyStopping.HeldOutRows, after.EarlyStopping!.HeldOutRows);
        Assert.NotEqual(before.EarlyStopping.Scores[0], after.EarlyStopping.Scores[0]);
        AssertSameBits([before.StartingValue], [after.StartingValue]);
        var trees = Math.Min(before.TreeCount, after.TreeCount);
        Assert.True(trees > 1);
        var nodes = trees < before.TreeCount ? before.Roots[trees] : before.Nodes.Length;
        Assert.Equal(before.Nodes[..nodes], after.Nodes[..nodes]);
    }

    [Fact]
    public void AHuberScoreCanBeFiniteEvenWhenTheHeldOutErrorOverflows()
    {
        var loss = RegressionLoss.Huber(0.25);
        var plan = TreeRegressors.BoostedTrees(trees: 1, loss: loss).StopEarly(Splits.FromAssignments([-1, -1, 0]));
        var x = Column(1, 2, 3);
        double[] y = [double.MaxValue, double.MaxValue, double.MinValue];
        var model = plan.Fit(x, y, s_options, Token);
        var weighted = plan.FitWeighted(x, y, [1, 1, 1], s_options, Token);
        Assert.Equal(double.MaxValue / 2, model.EarlyStopping!.Scores[0][0]);
        Assert.Equal(weighted.EarlyStopping!.Scores[0], model.EarlyStopping.Scores[0]);
    }

    [Fact]
    public void RSquaredKeepsAllFourImprovingTrees()
    {
        var x = Column(1, 4, 1, 4, 1, 4, 1, 4);
        double[] y = [0, 10, 0, 10, 0, 10, 0, 10];
        int[] groups = [1, 1, 2, 2, 3, 3, 4, 4];
        var split = Splits.GroupHoldout(0.25, groups);
        var trees = TreeRegressors.BoostedTrees(trees: 4, learningRate: 0.5);
        var plan = trees.StopEarly(split, patience: 2, scores: [ValidationScore.RSquared]);
        ReadOnlyLists.TryReplaceFirst(plan.Scores, ValidationScore.MeanAbsoluteError);
        Assert.True(plan.HigherIsBetter);
        Assert.True(plan.AcceptsWeights);
        var progress = new BoostingProgress();
        var model = plan.FitWithProgress(x, y, progress, options: s_options, cancellationToken: Token);
        Assert.Equal(4, model.TreeCount);
        Assert.Equal([0.0, 0.75, 0.9375, 0.984375, 0.99609375], model.EarlyStopping!.Scores[0]);
        Assert.Equal(ValidationScore.RSquared.Name, progress.Read().ScoreName);
        Assert.Equal(model.TreeCount, progress.Read().RetainedTreeCount);

        double[] weights = [1, 1, 1, 1, 1, 1, 1, 1];
        AssertSameModel(model, plan.FitWeighted(x, y, weights, s_options, Token));
        var unweighted = trees.StopEarly(split, scores:
            [ValidationScore.RSquared, new("other", Metrics.MeanAbsoluteError, BestScore.Smallest)]);
        Assert.False(unweighted.AcceptsWeights);
        Assert.Throws<NotSupportedException>(() => unweighted.FitWeighted(x, y, weights, s_options, Token));
    }

    [Fact]
    public void TheDirectionOfTheFirstMetricDecides()
    {
        var (x, y) = NoisyData();
        var split = Splits.Holdout(0.25);

        // The best R² and the lowest RMSE belong to the same number of trees.
        var lowest = Plan.StopEarly(split, 20, [ValidationScore.RootMeanSquaredError, ValidationScore.RSquared])
            .Fit(x, y, s_options, Token);
        var highest = Plan.StopEarly(split, 20, [ValidationScore.RSquared]).Fit(x, y, s_options, Token);
        AssertSameModel(lowest, highest);
        Assert.Equal(lowest.EarlyStopping!.Scores[1], highest.EarlyStopping!.Scores[0]);
        Assert.Equal(highest.EarlyStopping.Scores[0].Max(), highest.EarlyStopping.Scores[0][highest.TreeCount]);
    }

    [Fact]
    public void ATieKeepsTheFewestTreesAndNoTreeCanBeBest()
    {
        var (x, y) = NoisyData();

        // The score falls three times and then never again.
        var calls = 0;
        var model = Plan.StopEarly(Splits.Holdout(0.25), patience: 5,
            [new("loss", (_, _) => Math.Max(10 - calls++, 7), BestScore.Smallest)]).Fit(x, y, s_options, Token);
        Assert.Equal(3, model.TreeCount);
        Assert.Equal([10.0, 9, 8, 7, 7, 7, 7, 7, 7], model.EarlyStopping!.Scores[0]);

        var none = Plan.StopEarly(Splits.Holdout(0.25), patience: 1, [new("constant", (_, _) => 1, BestScore.Smallest)])
            .Fit(x, y, s_options, Token);
        Assert.Equal(0, none.TreeCount);
        Assert.Equal(2, none.EarlyStopping!.Scores[0].Count);
        AssertSameBits([none.StartingValue], none.Predict(Tensor.Create<double>([1, 2, 3, 4], [1, 4])));
        Assert.Equal([0, 0, 0, 0], none.SplitCounts.ToArray());
    }

    [Fact]
    public void AFitThatKeepsImprovingUsesEveryTree()
    {
        var (x, y) = NoisyData();
        var score = 0.0;
        var model = TreeRegressors.BoostedTrees(7)
            .StopEarly(Splits.Holdout(0.25), 1, [new("loss", (_, _) => score--, BestScore.Smallest)])
            .Fit(x, y, s_options, Token);
        Assert.Equal(7, model.TreeCount);
        Assert.Equal(8, model.EarlyStopping!.Scores[0].Count);
    }

    [Fact]
    public void WeightsActAsCopiesAndLabelsStillMatchTheRowsWithWeightZero()
    {
        // Without samples, the split alone decides which rows train. It has a label for each row, including those of weight 0.
        var (x, y) = NoisyData(levels: 10);
        double[] weights = [.. Enumerable.Range(0, RowCount).Select(row => (double)((row + (row / 40)) % 3))];
        int[] copies = [.. Enumerable.Range(0, RowCount).SelectMany(row => Enumerable.Repeat(row, (int)weights[row]))];
        int[] assignments = [.. s_groups.Select(group => group % 4 == 0 ? 0 : -1)];
        var plan = TreeRegressors.BoostedTrees(100, 0.3, tree: Plan.Tree);
        var weighted = plan.StopEarly(Splits.FromAssignments(assignments), 10).FitWeighted(x, y, weights, s_options, Token);
        var repeated = plan.StopEarly(Splits.FromAssignments([.. copies.Select(row => assignments[row])]), 10)
            .Fit(Rows(x, copies), [.. copies.Select(row => y[row])], s_options, Token);
        Assert.True(repeated.TreeCount > 1);
        Assert.Equal(repeated.TreeCount, weighted.TreeCount);
        Assert.Equal(repeated.SplitCounts.ToArray(), weighted.SplitCounts.ToArray());
        foreach (var (expected, actual) in repeated.EarlyStopping!.Scores[0].Zip(weighted.EarlyStopping!.Scores[0]))
        {
            Assert.Equal(expected, actual, 1e-10);
        }

        // Weights of 1 change nothing, bit for bit.
        var ones = plan.StopEarly(Splits.Holdout(0.25), 10).FitWeighted(x, y, [.. y.Select(_ => 1.0)], s_options, Token);
        AssertSameModel(plan.StopEarly(Splits.Holdout(0.25), 10).Fit(x, y, s_options, Token), ones);
    }

    [Fact]
    public void ARandomSplitLeavesOutTheRowsWithWeightZero()
    {
        // Only one row in eight counts. The fit must be the same, bit for bit, as if the others were not there.
        var (x, y) = NoisyData();
        double[] weights = [.. Enumerable.Range(0, RowCount).Select(row => row % 8 == 3 ? 1 + (row % 5) : 0.0)];
        int[] rows = [.. Enumerable.Range(0, RowCount).Where(row => weights[row] > 0)];
        for (var seed = 0UL; seed < 20; seed++)
        {
            var options = new FitOptions { Seed = seed };
            var plan = Plan.StopEarly(Splits.Holdout(0.1), 10);
            var all = plan.FitWeighted(x, y, weights, options, Token);
            var alone = plan.FitWeighted(Rows(x, rows), [.. rows.Select(row => y[row])], [.. rows.Select(row => weights[row])],
                options, Token);
            AssertSameModel(alone, all);
            Assert.Equal(alone.EarlyStopping!.Scores[0], all.EarlyStopping!.Scores[0]);
            Assert.Equal(alone.EarlyStopping.HeldOutRows.Select(row => rows[row]), all.EarlyStopping.HeldOutRows);
        }

        double[] single = [.. weights.Select((_, row) => row == 3 ? 1.0 : 0)];
        var error = Assert.Throws<ArgumentException>(() =>
            Plan.StopEarly(Splits.Holdout(0.1)).FitWeighted(x, y, single, s_options, Token));
        Assert.Equal("weights", error.ParamName);
    }

    [Fact]
    public void APipelineCannotUseLabelsWithRowsOfWeightZero()
    {
        // The pipeline leaves out the row of weight 0, but the split still has its label. The first step needs complete features.
        var (_, y) = NoisyData();
        var x = Column(y);
        int[] groups = [.. Enumerable.Range(0, RowCount).Select(row => row / 4)];
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Plan.StopEarly(Splits.GroupHoldout(0.25, groups), 10));
        double[] weights = [.. Enumerable.Repeat(2.0, RowCount)];
        Assert.NotEmpty(plan.FitWeighted(x, y, weights, s_options, Token).Model.EarlyStopping!.HeldOutRows);
        weights[5] = 0;
        var error = Assert.Throws<ArgumentException>(() => plan.FitWeighted(x, y, weights, s_options, Token));
        Assert.Contains("a pipeline leaves out those of weight 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CrossValidationCanHoldOutPartOfEachFold()
    {
        var (x, y) = NoisyData();
        var plan = Plan.StopEarly(Splits.Holdout(0.2), 10);
        var result = Validation.CrossValidateWithModels(plan, x, y, Splits.KFold(4), Metrics.MeanAbsoluteError, s_options, Token);
        Assert.All(result.FoldModels, model => Assert.Equal(24, model.EarlyStopping!.HeldOutRows.Count));
        Assert.InRange(result.PooledScore, 0.1, 0.9);
    }

    [Theory]
    [InlineData("groups")]
    [InlineData("classes")]
    [InlineData("fixed")]
    public void EachFoldOfAValidationDividesItsOwnRowsByTheirLabels(string kind)
    {
        var (x, y) = NoisyData();
        var split = Splits.GroupKFold(4, s_groups);
        var holdout = kind switch
        {
            "groups" => Splits.GroupHoldout(0.25, s_groups),
            "classes" => Splits.StratifiedHoldout(0.25, Array.ConvertAll(s_groups, group => group % 3)),
            _ => Splits.FromAssignments(Array.ConvertAll(s_groups, group => group % 5 == 0 ? 0 : -1)),
        };
        var plan = Plan.StopEarly(holdout, 10);
        var result = Validation.CrossValidateWithModels(plan, x, y, split, Metrics.MeanAbsoluteError, s_options, Token);
        for (var fold = 0; fold < 4; fold++)
        {
            // The report gives positions in the training rows of the fold.
            int[] training = [.. Enumerable.Range(0, RowCount).Where(row => result.FoldAssignments[row] != fold)];
            int[] heldOut = [.. result.FoldModels[fold].EarlyStopping!.HeldOutRows.Select(position => training[position])];
            int[] kept = [.. training.Except(heldOut)];
            switch (kind)
            {
                case "groups":
                    Assert.NotEmpty(heldOut);
                    Assert.Empty(heldOut.Select(row => s_groups[row]).Intersect(kept.Select(row => s_groups[row])));
                    break;
                case "classes":
                    Assert.All(Enumerable.Range(0, 3), label => Assert.Equal(
                        training.Count(row => s_groups[row] % 3 == label) / 4.0,
                        heldOut.Count(row => s_groups[row] % 3 == label), 1.0));
                    break;
                default:
                    Assert.Equal(training.Where(row => s_groups[row] % 5 == 0), heldOut);
                    break;
            }
        }

        // Every method divides the rows of a fold in the same way.
        var scores = new ValidationScores(ValidationScore.MeanAbsoluteError);
        double[] ones = [.. Enumerable.Repeat(1.0, RowCount)];
        Assert.Equal(result.PooledScore, Validation.CrossValidateRepeated(plan, x, y, Splits.Repeat(split, 1), scores,
            s_options, Token).MeanPooledScore);
        Assert.Equal(result.PooledScore, Validation.CrossValidate(scores, plan, x, y, split, s_options, Token).PooledScore);
        Assert.Equal(result.PooledScore, Validation.CrossValidateWeighted(plan, x, y, ones, split, Metrics.MeanAbsoluteError,
            options: s_options, cancellationToken: Token).PooledScore);
        Assert.Equal(result.PooledScore, Validation.SelectBest([plan], x, y, split, Metrics.MeanAbsoluteError,
            BestScore.Smallest, options: s_options, cancellationToken: Token).Scores[0].PooledScore);
    }

    [Fact]
    public void AHoldoutForOtherRowsIsRefusedInValidation()
    {
        // The holdout has as many labels as a fold has training rows, but they are not the labels of those rows.
        var (x, y) = NoisyData();
        var plan = Plan.StopEarly(Splits.GroupHoldout(0.25, s_groups[..120]));
        var error = Assert.Throws<ArgumentException>(() =>
            Validation.CrossValidate(plan, x, y, Splits.KFold(4), Metrics.MeanAbsoluteError, s_options, Token));
        Assert.Contains("120 rows, but the data have 160", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("groups")]
    [InlineData("classes")]
    [InlineData("fixed")]
    public void NestedSearchRestrictsTheStoppingHoldoutToEachFit(string kind)
    {
        // Twelve children have two visits each. The target is the source row, so we can see which visits
        // the stopping metric received before the first tree and after it.
        int[] all = [.. Enumerable.Range(0, 24)];
        double[] y = [.. all.Select(i => (double)i)];
        ValidationSplit Holdout(int[] rows) => kind switch
        {
            "groups" => Splits.GroupHoldout(0.25, Array.ConvertAll(rows, i => i % 12)),
            "classes" => Splits.StratifiedHoldout(0.25, Array.ConvertAll(rows, i => i / 12)),
            _ => Splits.FromAssignments(Array.ConvertAll(rows, i => i < 12 ? 0 : -1)),
        };

        var seen = new Queue<double[]>();
        var trees = TreeRegressors.BoostedTrees(trees: 1);
        var score = new ValidationScore("record", Record, BestScore.Smallest);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(trees.StopEarly(Holdout(all), scores: [score]));
        var result = Validation.EvaluateSelection([plan], Column(y), y,
            Splits.FromAssignments(Array.ConvertAll(all, i => i % 3)),
            rows => Splits.FromAssignments([.. rows.Select(i => i / 3 % 2)]),
            Metrics.MeanAbsoluteError, BestScore.Smallest, options: s_options, cancellationToken: Token);
        for (var fold = 0; fold < 3; fold++)
        {
            var settings = new FitOptions { Seed = result.Selections[fold].Seed };
            int[] training = [.. all.Where(i => i % 3 != fold)];
            Check([.. training.Where(i => i / 3 % 2 == 1)], settings);
            Check([.. training.Where(i => i / 3 % 2 == 0)], settings);
            Check(training, settings);
        }

        Assert.Empty(seen);

        double Record(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        {
            seen.Enqueue(targets.ToArray());
            return Metrics.MeanAbsoluteError(targets, predictions);
        }

        void Check(int[] rows, FitOptions settings)
        {
            var targets = Array.ConvertAll(rows, i => y[i]);
            var model = trees.StopEarly(Holdout(rows)).Fit(Column(targets), targets, settings, Token);
            double[] expected = [.. model.EarlyStopping!.HeldOutRows.Select(i => targets[i])];
            Assert.Equal(expected, seen.Dequeue());
            Assert.Equal(expected, seen.Dequeue());
        }
    }

    [Fact]
    public void AClassTooSmallForEarlyStoppingIdentifiesItsSourceRow()
    {
        // The outer split removes row 0. The inner split removes rows 1 and 4.
        // Row 3 is now the only "wet" visit, at position 1 in the fit.
        string[] classes = ["wet", "dry", "dry", "wet", "wet", "dry"];
        var plan = Plan.StopEarly(Splits.StratifiedHoldout(0.5, classes));
        double[] targets = [1, 2, 3, 4, 5, 6];
        var error = Assert.Throws<InvalidOperationException>(() => Validation.EvaluateSelection([plan], Column(targets),
            targets, Splits.FromAssignments([0, -1, -1, -1, -1, -1]), _ => Splits.FromAssignments([0, -1, -1, 0, -1]),
            Metrics.MeanAbsoluteError, BestScore.Smallest, options: s_options, cancellationToken: Token));
        Assert.Contains("outer fold 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("plan at index 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("source row 3", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidRequestsAreRefused()
    {
        var (x, y) = NoisyData();
        var holdout = Splits.Holdout(0.25);
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(Splits.KFold(3)));
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(holdout, scores: []));
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(holdout, scores: [null!]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Plan.StopEarly(holdout, patience: 0));

        Assert.Throws<ArgumentException>("scores", () => Plan.StopEarly(holdout, scores: [ValidationScore.LogLoss]));
        Assert.Throws<ArgumentException>("scores", () => Plan.StopEarly(holdout, scores: [ValidationScore.AveragePrecision]));
        Assert.Throws<ArgumentException>("scores", () =>
            Plan.StopEarly(holdout, scores: [ValidationScore.RSquared, ValidationScore.RSquared]));
        Assert.Throws<InvalidOperationException>(() =>
            Plan.StopEarly(holdout, scores: [new("missing", (_, _) => double.NaN, BestScore.Smallest)])
                .Fit(x, y, s_options, Token));
        var first = Splits.FromAssignments([.. Enumerable.Range(0, RowCount).Select(row => row < 40 ? 0 : -1)]);
        foreach (var start in new[] { 0, 40 })
        {
            // Every held-out row has weight 0, and then every training row.
            double[] weights = [.. Enumerable.Range(0, RowCount).Select(row => row < 40 == (start == 0) ? 0.0 : 1)];
            var error = Assert.Throws<ArgumentException>(() => Plan.StopEarly(first).FitWeighted(x, y, weights, s_options, Token));
            Assert.Equal("weights", error.ParamName);
        }

        Assert.Throws<ArgumentException>(() => Plan.StopEarly(first).Fit(Column(1, 2, 3), [1, 2, 3], s_options, Token));
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(holdout).Fit(Column(1), [1], s_options, Token));
        Assert.Throws<ArgumentException>(() => Plan.StopEarly(holdout).Fit(Column(1, 2), [1, double.NaN], s_options, Token));
        Assert.Throws<OperationCanceledException>(() => Plan.StopEarly(holdout).Fit(x, y, s_options, new CancellationToken(true)));
    }

    private static (Tensor<double> X, double[] Y) NoisyData(int levels = 0)
    {
        var (x, y) = MakeData(RowCount, 4, levels);
        var random = new Philox(7);
        return (x, [.. y.Select(value => value + (2 * random.NextDouble()))]);
    }
}
