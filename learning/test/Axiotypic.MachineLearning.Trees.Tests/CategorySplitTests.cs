// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class CategorySplitTests
{
    private const double Missing = double.NaN;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OneSplitSeparatesTheMiddleCategoryFromTheOthers()
    {
        // Categories a, b and c have the numbers 0, 1 and 2.
        var x = Column(0, 1, 2);
        var tree = Tree(maxLeaves: 2);
        Assert.Equal([10.0, 0, 10], tree.Fit(x, [10, 0, 10], cancellationToken: Token).Predict(x));
        Assert.Equal([10.0, 0, 10], TreeRegressors.BoostedTrees(1, 1, tree: tree).Fit(x, [10, 0, 10], cancellationToken: Token)
            .Predict(x));

        // A node of three rows with p = 2/3 moves a row with label 1 by 1 / p and one with label 0 by -1 / (1 - p).
        var start = Math.Log(2);
        var classifier = TreeClassifiers.BoostedTrees(1, 1, tree: tree).Fit(x, [1, 0, 1], cancellationToken: Token);
        AssertClose([start + 1.5, start - 3, start + 1.5], classifier.PredictLogOdds(x), 1e-14);

        // One cut on the numbers cannot do that.
        Assert.NotEqual([10.0, 0, 10], TreeRegressors.RegressionTree(maxLeaves: 2).Fit(x, [10, 0, 10], cancellationToken: Token)
            .Predict(x));
    }

    [Fact]
    public void TheDefaultsPullEachSideTowardTheNode()
    {
        // With 20 rows of each category the mean is 20 / 3. Ten more rows with that value give b 200 / 3 / 30, and a and c
        // (400 + 200 / 3) / 50.
        var x = Column([.. Enumerable.Range(0, 60).Select(row => row % 3)]);
        double[] y = [.. Enumerable.Range(0, 60).Select(row => row % 3 == 1 ? 0.0 : 10)];
        var categories = new CategoryColumns([0]);
        Assert.Equal((10, 10.0), (categories.MinRows, categories.Shrinkage));
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: categories);
        Assert.Same(categories, tree.Categories);
        AssertClose([28.0 / 3, 20.0 / 9, 28.0 / 3], tree.Fit(x, y, cancellationToken: Token).Predict(Column(0, 1, 2)), 1e-13);

        // The gain is the squared distance to the mean over the rows plus 10, times the squared rows.
        var gain = Math.Pow(20 * 20.0 / 3, 2) * ((1 / 30.0) + (1 / 50.0));
        AssertClose([gain], TreeRegressors.BoostedTrees(1, 1, tree: tree).Fit(x, y, cancellationToken: Token).TotalGains.ToArray(),
            1e-10);

        // A constant far from 0 stays where it is.
        Assert.Equal(1e6, tree.Fit(x, [.. y.Select(_ => 1e6)], cancellationToken: Token).Predict(Column(1))[0]);
    }

    // Compares the gain with that of every set of categories, worked out from the penalized errors.
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(4, 0, 0)]
    [InlineData(0, 0, 3)]
    [InlineData(2.5, 0.7, 1.5)]
    public void NoOtherSetOfCategoriesHasALargerGain(double shrinkage, double l1Penalty, double l2Penalty)
    {
        const int Count = 6;
        var splits = 0;
        for (var seed = 0UL; seed < 60; seed++)
        {
            var random = new Philox(seed);
            var rows = 12 + (int)(20 * random.NextDouble());
            var x = new double[rows];
            var y = new double[rows];
            var weights = new double[rows];
            for (var row = 0; row < rows; row++)
            {
                // The last code stands for a missing value in half of the samples. Every weight is at least 1, so no category is rare.
                x[row] = Math.Floor(Count * random.NextDouble());
                y[row] = 3 + x[row] % 3 + (4 * random.NextDouble());
                weights[row] = seed % 3 == 0 ? 1 + random.NextDouble() : 1;
            }

            double[] values = [.. x.Select(code => code == Count - 1 && seed % 2 == 0 ? Missing : code)];
            var tree = Tree(maxLeaves: 2, shrinkage: shrinkage, l1Penalty: l1Penalty, l2Penalty: l2Penalty);
            var gain = TreeRegressors.BoostedTrees(1, 1, tree: tree).FitWeighted(Column(values), y, weights, cancellationToken: Token)
                .TotalGains[0];

            // A boosted tree learns the distance from the mean. A single one learns the targets, here with a mean of 0.75.
            var offset = Mean(_ => true);
            CheckGain(gain);
            if (seed % 3 != 0)
            {
                offset -= 0.75;
                CheckGain(tree.Fit(Column(values), [.. y.Select(value => value - offset)], cancellationToken: Token).Nodes[0].Gain);
            }

            void CheckGain(double actual)
            {
                var all = LeastError(_ => true, 0, 0);
                var center = LeastErrorAt(_ => true, 0, 0);
                var best = double.NegativeInfinity;
                for (var set = 1; set < (1 << Count) - 1; set++)
                {
                    bool IsLeft(int row) => ((set >> (int)x[row]) & 1) != 0;
                    if (Enumerable.Range(0, rows).Any(IsLeft) && !Enumerable.Range(0, rows).All(IsLeft))
                    {
                        best = Math.Max(best, all - LeastError(IsLeft, shrinkage, center)
                            - LeastError(row => !IsLeft(row), shrinkage, center));
                    }
                }

                // Penalties can make every split a loss. The tree then has none.
                splits += best > 0 ? 1 : 0;
                Assert.Equal(Math.Max(0, best), actual, 1e-9 * (1 + all));
            }

            double Mean(Func<int, bool> isIn) => Enumerable.Range(0, rows).Where(isIn).Sum(row => weights[row] * y[row])
                / Enumerable.Range(0, rows).Where(isIn).Sum(row => weights[row]);

            // The value with the smallest penalized error, from its derivative.
            double LeastErrorAt(Func<int, bool> isIn, double extra, double center)
            {
                int[] side = [.. Enumerable.Range(0, rows).Where(isIn)];
                var sum = side.Sum(row => weights[row] * (y[row] - offset)) + (extra * center);
                return Math.Sign(sum) * Math.Max(0, Math.Abs(sum) - l1Penalty)
                    / (side.Sum(row => weights[row]) + l2Penalty + extra);
            }

            double LeastError(Func<int, bool> isIn, double extra, double center)
            {
                var value = LeastErrorAt(isIn, extra, center);
                return Enumerable.Range(0, rows).Where(isIn).Sum(row => weights[row] * Math.Pow(y[row] - offset - value, 2))
                    + (2 * l1Penalty * Math.Abs(value)) + (l2Penalty * value * value) + (extra * Math.Pow(value - center, 2));
            }
        }

        Assert.True(splits > 60);
    }

    // Small samples with few targets often have categories with equal means, and splits with equal gains.
    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(4, 1.5, 0)]
    [InlineData(6, 3, 0.4)]
    public void OtherNumbersForTheCategoriesGiveTheSamePredictions(int minRows, double shrinkage, double penalty)
    {
        const int Count = 80;
        var splits = 0;
        for (var seed = 0UL; seed < 60; seed++)
        {
            var random = new Philox(seed);
            var (x, y, weights) = MakeCategories(ref random, Count, levels: 9);
            double[] labels = [0, 1, .. y[2..].Select(value => value > 1 ? 1.0 : 0)];

            // Renumber the categories of the first two columns. Half of the time the numbers are too far apart for a table.
            var step = seed % 2 == 0 ? 1 : 100_003;
            int[] order = [.. Enumerable.Range(0, 9)];
            for (var i = 8; i > 0; i--)
            {
                var other = (int)((i + 1) * random.NextDouble());
                (order[i], order[other]) = (order[other], order[i]);
            }

            var renamed = Tensor.Create<double>([.. x.Select((value, i) => i % 3 == 2 || double.IsNaN(value)
                ? value : order[(int)value] * (double)step)], [Count, 3]);
            var original = Tensor.Create(x, [Count, 3]);
            var tree = TreeRegressors.RegressionTree(maxLeaves: 6, minRowsPerLeaf: 3, l1Penalty: penalty, l2Penalty: penalty,
                categories: new CategoryColumns([1, 0], minRows, shrinkage));
            AssertSameBits(tree.Fit(original, y, cancellationToken: Token).Predict(original),
                tree.Fit(renamed, y, cancellationToken: Token).Predict(renamed));
            var options = new FitOptions { Seed = seed };
            foreach (var loss in new[] { "squared", "absolute", "huber" })
            {
                var plan = TreeRegressors.BoostedTrees(4, 0.4, Loss(loss), tree, rowShare: seed % 3 == 0 ? 0.8 : 1);
                var (first, second) = (plan.FitWeighted(original, y, weights, options, Token),
                    plan.FitWeighted(renamed, y, weights, options, Token));
                AssertSameBits(first.Predict(original), second.Predict(renamed));
                AssertSameBits(first.TotalGains.ToArray(), second.TotalGains.ToArray());
                splits += first.SplitCounts[0] + first.SplitCounts[1];
            }

            var classifier = TreeClassifiers.BoostedTrees(4, 0.4, tree: tree);
            AssertSameBits(classifier.Fit(original, labels, options, Token).PredictLogOdds(original),
                classifier.Fit(renamed, labels, options, Token).PredictLogOdds(renamed));
        }

        Assert.True(splits > 300);
    }

    [Fact]
    public void ACategoryOfAnotherSetOfRowsCountsAsMissingAndLeavesTheModelAlone()
    {
        // Missing values are like category 0. Category 7 occurs only in the held-out rows, with extreme targets.
        double[] x = [.. Enumerable.Range(0, 60).Select(row => row < 48 ? (row % 4 == 3 ? Missing : row % 4) : 7)];
        double[] y = [.. x.Select((code, row) => code switch { 0 or Missing => 5, 1 => 1, 2 => 2, _ => 1000 } + (0.01 * (row % 5)))];
        int[] assignments = [.. Enumerable.Range(0, 60).Select(row => row < 48 ? -1 : 0)];
        var tree = Tree(maxLeaves: 3);
        var plan = TreeRegressors.BoostedTrees(10, 0.5, tree: tree);
        var options = new FitOptions { Seed = 1 };
        var alone = plan.Fit(Column(x[..48]), y[..48], options, Token);
        var probe = Column(7, Missing, 0, 1, 2, 12_345);

        // In cross-validation.
        var folds = Validation.CrossValidateWithModels(plan, Column(x), y, Splits.FromAssignments(assignments), options, Token);
        var model = Assert.Single(folds.FoldModels);
        AssertSameModel(alone, model);
        AssertSameBits(alone.Predict(probe), model.Predict(probe));
        Assert.Equal(alone.Predict(Column(Missing))[0], folds.Predictions[59]);
        Assert.Equal(12, model.CountNewCategories(Column(x)).RowCount);

        // In early stopping, which keeps every tree if the score always improves.
        var step = 0;
        var stopped = plan.StopEarly(Splits.FromAssignments(assignments), 10, [(_, _, _) => -step++])
            .Fit(Column(x), y, options, Token);
        Assert.Equal(10, stopped.TreeCount);
        AssertSameModel(alone, stopped);
        AssertSameBits(alone.Predict(probe), stopped.Predict(probe));
        Assert.Equal(12, stopped.EarlyStopping!.NewCategories.RowCount);
        Assert.Equal([12], stopped.EarlyStopping.NewCategories.ByColumn);

        // A new category gives the prediction for a missing value, which here differs from every category but one.
        var predictions = alone.Predict(probe);
        Assert.Equal(predictions[1], predictions[0]);
        Assert.Equal(predictions[1], predictions[5]);
        Assert.Equal(5, predictions[0], 0.1);
        Assert.True(predictions[3] < 3 && predictions[4] < 3);
        var categories = Assert.Single(alone.Categories);
        Assert.Equal((0, 3), (categories.Column, categories.Codes.Count));
        Assert.Equal([0, 1, 2], categories.Codes);
        Assert.Empty(categories.PooledCodes);
        var counts = alone.CountNewCategories(probe);
        Assert.Equal((2, 2), (counts.RowCount, counts.ByColumn[0]));

        // The test must be able to fail. With the new rows in training, the model changes.
        Assert.NotEqual(predictions, plan.Fit(Column(x), y, options, Token).Predict(probe));
    }

    [Fact]
    public void AStoppedClassifierLearnsOnlyFromItsTrainingRows()
    {
        const int Count = 300;
        var random = new Philox(452);
        var (x, y, _) = MakeCategories(ref random, Count, levels: 8);
        double[] labels = [.. y.Select(value => value > 1 ? 1.0 : 0)];
        int[] assignments = [.. Enumerable.Range(0, Count).Select(row => row % 3 == 0 ? 0 : -1)];
        int[] training = [.. Enumerable.Range(0, Count).Where(row => row % 3 != 0)];
        int[] heldOut = [.. Enumerable.Range(0, Count).Where(row => row % 3 == 0)];

        // Two held-out rows have a new category, and one of them has two.
        (x[0], x[1], x[9 * 3]) = (70, 80, 90);
        var data = Tensor.Create(x, [Count, 3]);
        var plan = TreeClassifiers.BoostedTrees(30, 0.3, tree: TreeRegressors.RegressionTree(maxLeaves: 5,
            categories: new CategoryColumns([0, 1], minRows: 5, shrinkage: 1)));
        var options = new FitOptions { Seed = 3 };
        var stopped = plan.StopEarly(Splits.FromAssignments(assignments), 5).Fit(data, labels, options, Token);
        var report = stopped.EarlyStopping!;
        Assert.InRange(stopped.TreeCount, 1, 30);
        Assert.Equal(2, report.NewCategories.RowCount);
        Assert.Equal([2, 1, 0], report.NewCategories.ByColumn);
        var alone = TreeClassifiers.BoostedTrees(stopped.TreeCount, 0.3, tree: plan.Tree)
            .Fit(Rows(data, training), [.. training.Select(row => labels[row])], options, Token);
        AssertSameBits(alone.PredictLogOdds(data), stopped.PredictLogOdds(data));

        // The fit scored the held-out rows as the model predicts them.
        Assert.Equal(Metrics.LogLoss([.. heldOut.Select(row => labels[row])], stopped.PredictProbabilities(Rows(data, heldOut))),
            report.Scores[0][stopped.TreeCount], 1e-14);
        Assert.True(stopped.SplitCounts[0] + stopped.SplitCounts[1] > 0);
    }

    [Fact]
    public void ACategoryNeedsEnoughRowsForABranchOfItsOwn()
    {
        // Nine rows of category 2 stand out. The others are alike.
        double[] x = [.. Enumerable.Range(0, 60).Select(row => row < 9 ? 2.0 : row % 2)];
        double[] y = [.. x.Select(code => code == 2 ? 1000.0 : 1)];
        var probe = Column(0, 1, 2);
        var ten = new CategoryColumns([0], minRows: 10, shrinkage: 0);
        var nine = new CategoryColumns([0], minRows: 9, shrinkage: 0);
        double Spread(CategoryColumns categories)
        {
            var values = TreeRegressors.RegressionTree(categories: categories).Fit(Column(x), y, cancellationToken: Token)
                .Predict(probe);
            return values.Max() - values.Min();
        }

        Assert.Equal(0, Spread(ten));
        Assert.Equal(999, Spread(nine), 1e-9);

        // Neither can it have a branch that it shares with one missing value only.
        x[9] = Missing;
        y[9] = 1000;
        var eleven = new CategoryColumns([0], minRows: 11, shrinkage: 0);
        Assert.Equal(0, Spread(eleven));

        // A weight counts as rows.
        var plan = TreeRegressors.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(categories: eleven));
        double[] weights = [.. y.Select(value => value == 1000 ? 2.0 : 1)];
        weights[9] = 1;
        var weighted = plan.FitWeighted(Column(x), y, weights, cancellationToken: Token).Predict(probe);
        AssertClose([1, 1, 1000], weighted, 1e-9);
    }

    // Follows the training rows through every tree.
    [Theory]
    [InlineData(5, 1)]
    [InlineData(12, 4)]
    public void ARareCategoryFollowsTheMissingValuesInEveryNode(int minRows, double shrinkage)
    {
        const int Count = 400;
        var (splits, rare) = (0, 0);
        for (var seed = 0UL; seed < 10; seed++)
        {
            var random = new Philox(seed);
            var (x, y, _) = MakeCategories(ref random, Count, levels: 25);
            var data = Tensor.Create(x, [Count, 3]);
            var model = TreeRegressors.BoostedTrees(8, 0.3, tree: TreeRegressors.RegressionTree(maxLeaves: 10,
                categories: new CategoryColumns([0, 1], minRows, shrinkage))).Fit(data, y, cancellationToken: Token);
            Assert.All(model.Categories, column => Assert.Equal(25, column.Codes.Count));
            foreach (var root in model.Roots)
            {
                Visit(model, x, root, [.. Enumerable.Range(0, Count)]);
            }
        }

        Assert.True(splits > 100 && rare > 100);

        void Visit(BoostedTreesRegressionModel model, double[] x, int index, int[] rows)
        {
            var node = model.Nodes[index];
            if (node.Left == 0)
            {
                return;
            }

            bool IsLeft(double value) => double.IsNaN(value) ? node.MissingLeft
                : node.Set == 0 ? value <= node.Number : model.CategorySets[node.Set - 1].Contains((int)value);
            var sides = rows.ToLookup(row => IsLeft(x[(row * 3) + node.Column]));
            if (node.Set != 0)
            {
                splits++;
                Assert.True(sides[true].Count() >= minRows && sides[false].Count() >= minRows);
                foreach (var group in rows.GroupBy(row => x[(row * 3) + node.Column]).Where(group => group.Count() < minRows))
                {
                    rare++;
                    Assert.Equal(node.MissingLeft, IsLeft(group.Key));
                }
            }

            Visit(model, x, node.Left, [.. sides[true]]);
            Visit(model, x, node.Left + 1, [.. sides[false]]);
        }
    }

    [Theory]
    [InlineData("squared")]
    [InlineData("huber")]
    [InlineData("classifier")]
    public void AWeightActsAsCopies(string loss)
    {
        const int Count = 60;
        for (var seed = 0UL; seed < 100; seed++)
        {
            var random = new Philox(seed);
            var (values, y, weights) = MakeCategories(ref random, Count, levels: 6);
            var x = Tensor.Create(values, [Count, 3]);
            int[] copies = [.. Enumerable.Range(0, Count).SelectMany(row => Enumerable.Repeat(row, (int)weights[row]))];
            var tree = TreeRegressors.RegressionTree(maxLeaves: 5, minRowsPerLeaf: 3,
                categories: new CategoryColumns([0, 1], minRows: 6, shrinkage: 2));
            double[] expected;
            double[] actual;
            if (loss == "classifier")
            {
                double[] labels = [0, 1, .. y[2..].Select(value => value > 1 ? 1.0 : 0)];
                var plan = TreeClassifiers.BoostedTrees(5, 0.3, tree: tree);
                expected = plan.Fit(Rows(x, copies), [.. copies.Select(row => labels[row])], cancellationToken: Token).PredictLogOdds(x);
                actual = plan.FitWeighted(x, labels, weights, cancellationToken: Token).PredictLogOdds(x);
            }
            else
            {
                // Regression compares every bit of a gain, so give it targets without ties. The absolute loss has only two slopes, so
                // its splits often tie, on numbers as well as on categories, and rounding then chooses one.
                double[] targets = [.. y.Select(value => value + random.NextDouble())];
                var plan = TreeRegressors.BoostedTrees(5, 0.3, Loss(loss), tree);
                expected = plan.Fit(Rows(x, copies), [.. copies.Select(row => targets[row])], cancellationToken: Token).Predict(x);
                actual = plan.FitWeighted(x, targets, weights, cancellationToken: Token).Predict(x);
            }

            AssertClose(expected, actual, 1e-9);
        }
    }

    [Fact]
    public void TwoCategoriesSplitAsTwoNumbersDo()
    {
        // With two values and no limits both kinds of split can only separate them. Rows outside the sample follow the bins of each
        // tree, so this also checks that path.
        const int Count = 200;
        var random = new Philox(7);
        double[] values = [.. Enumerable.Range(0, Count * 4).Select(_ => random.NextDouble() < 0.4 ? 1.0 : 0)];
        var x = Tensor.Create(values, [Count, 4]);
        double[] y = [.. Enumerable.Range(0, Count).Select(row => values[row * 4] + (2 * values[(row * 4) + 1] * values[(row * 4) + 2])
            + random.NextDouble())];
        var options = new FitOptions { Seed = 5 };
        var numbers = TreeRegressors.BoostedTrees(20, 0.3, tree: TreeRegressors.RegressionTree(maxLeaves: 4), rowShare: 0.6)
            .Fit(x, y, options, Token);
        var categories = TreeRegressors.BoostedTrees(20, 0.3, tree: Tree(maxLeaves: 4, columns: [0, 1, 2, 3]), rowShare: 0.6)
            .Fit(x, y, options, Token);
        Assert.Equal(numbers.SplitCounts.ToArray(), categories.SplitCounts.ToArray());
        AssertClose(numbers.TotalGains.ToArray(), categories.TotalGains.ToArray(), 1e-9);
        AssertClose(numbers.Predict(x), categories.Predict(x), 1e-12);
    }

    [Fact]
    public void TheNumberOfWorkersDoesNotChangeTheModel()
    {
        const int Count = 12_000;
        var random = new Philox(11);
        var (values, y, weights) = MakeCategories(ref random, Count, levels: 60);
        var x = Tensor.Create(values, [Count, 3]);
        double[] labels = [.. y.Select(value => value > 1 ? 1.0 : 0)];
        var plan = TreeClassifiers.BoostedTrees(5, 0.3, tree: TreeRegressors.RegressionTree(maxLeaves: 12,
            categories: new CategoryColumns([0, 1])), rowShare: 0.95);
        var one = plan.FitWeighted(x, labels, weights, new FitOptions { Seed = 2 }, Token);
        var four = plan.FitWeighted(x, labels, weights, new FitOptions { Seed = 2, MaxDegreeOfParallelism = 4 }, Token);
        BoostedTreesClassifierTests.AssertSameModel(one, four);
        AssertSameBits(one.PredictLogOdds(x), four.PredictLogOdds(x));
        Assert.True(one.SplitCounts[0] > 0 && one.SplitCounts[1] > 0);
    }

    [Fact]
    public void AColumnKeepsThe254CategoriesWithTheMostRows()
    {
        // Categories 0 to 299 have two rows, apart from 40 to 49 with one. Of those with two, the last to appear are 290 to 299
        // and 254 to 289, so 254 of the 290 stay.
        int[] codes = [.. Enumerable.Range(0, 300), .. Enumerable.Range(0, 300).Where(code => code is < 40 or > 49)];
        var learned = TrainingCategories.Learn(3, codes, []);
        Assert.Equal(3, learned.Column);
        Assert.Equal(Enumerable.Range(0, 300), learned.Codes);
        Assert.Equal([.. Enumerable.Range(40, 10), .. Enumerable.Range(264, 36)], learned.PooledCodes);
        Assert.Equal(254, learned.BinCount);
        Assert.Equal((0, 253, BinnedColumn.Missing, BinnedColumn.Missing, TrainingCategories.New),
            (learned.GetBin(0), learned.GetBin(263), learned.GetBin(45), learned.GetBin(299), learned.GetBin(300)));

        // The rows decide between equals, not the numbers. Here the largest numbers come first.
        Assert.Equal([.. Enumerable.Range(0, 36), .. Enumerable.Range(250, 10)],
            TrainingCategories.Learn(3, [.. codes.Select(code => 299 - code)], []).PooledCodes);

        // A weight can keep a category that has one row. Numbers that are far apart take another path.
        double[] weights = [.. codes.Select(code => code == 45 ? 5.0 : 1)];
        var heavy = TrainingCategories.Learn(0, [.. codes.Select(code => code * 1_000_000)], weights);
        Assert.Equal([.. Enumerable.Range(40, 10).Where(code => code != 45), .. Enumerable.Range(263, 37)],
            heavy.PooledCodes.Select(code => code / 1_000_000));
        Assert.Equal((TrainingCategories.New, BinnedColumn.Missing), (heavy.GetBin(1), heavy.GetBin(299_000_000)));

        // A pooled category gives the prediction for a missing value, but it is not new.
        double[] x = [.. codes.Select(code => (double)code), Missing, Missing];
        double[] y = [.. x.Select(code => double.IsNaN(code) ? 50 : code % 7)];
        var model = Tree(maxLeaves: 20).Fit(Column(x), y, cancellationToken: Token);
        var predictions = model.Predict(Column(299, Missing, 300, 5));
        Assert.Equal(predictions[1], predictions[0]);
        Assert.Equal(predictions[1], predictions[2]);
        Assert.NotEqual(predictions[1], predictions[3]);
        Assert.Equal(1, model.CountNewCategories(Column(299, Missing, 300, 5)).RowCount);
    }

    [Fact]
    public void OnlyMissingValuesGiveAColumnWithoutCategories()
    {
        var model = Tree(maxLeaves: 4).Fit(Column(Missing, Missing), [1, 3], cancellationToken: Token);
        Assert.Empty(Assert.Single(model.Categories).Codes);
        Assert.Equal([2.0, 2], model.Predict(Column(4, Missing)));
        Assert.Equal(1, model.CountNewCategories(Column(4, Missing)).RowCount);

        // A tree without room for a split still knows its categories.
        var stump = Tree(maxLeaves: 1).Fit(Column(4, 6), [1, 3], cancellationToken: Token);
        Assert.Equal([4, 6], Assert.Single(stump.Categories).Codes);
    }

    [Fact]
    public void AnEmptyListMarksNoColumn()
    {
        var (x, y) = MakeData(300, 3, levels: 12);
        var marked = TreeRegressors.BoostedTrees(5, tree: TreeRegressors.RegressionTree(categories: new CategoryColumns([])))
            .Fit(x, y, cancellationToken: Token);
        var plain = TreeRegressors.BoostedTrees(5).Fit(x, y, cancellationToken: Token);
        AssertSameModel(plain, marked);
        Assert.Empty(marked.Categories);
        Assert.Empty(plain.Categories);
        Assert.Equal([0, 0, 0], plain.CountNewCategories(x).ByColumn);
        using var file = new MemoryStream();
        marked.Save(file);
        Assert.True(file.Length > 0);
    }

    [Fact]
    public void AMatrixWithAStrideGivesTheSameModelAndPredictions()
    {
        const int Count = 200;
        var random = new Philox(12);
        var (values, y, _) = MakeCategories(ref random, Count, levels: 7);
        var x = Tensor.Create(values, [Count, 3]);

        // The same data with a column of infinity after each one. No row of the slice is contiguous.
        var wide = Tensor.Create<double>([.. values.SelectMany(value => new[] { value, double.PositiveInfinity })], [Count, 3, 2]);
        var strided = wide.AsReadOnlyTensorSpan()[.., .., ..1].Reshape([Count, 3]);
        var tree = Tree(maxLeaves: 6, columns: [0, 1]);
        var (model, same) = (tree.Fit(x, y, cancellationToken: Token), tree.FitSpan(strided, y, cancellationToken: Token));
        var plan = TreeRegressors.BoostedTrees(3, tree: tree);
        var (boosted, sameBoosted) = (plan.Fit(x, y, cancellationToken: Token), plan.FitSpan(strided, y, cancellationToken: Token));
        AssertSameBits(model.Predict(x), same.Predict(x));
        AssertSameModel(boosted, sameBoosted);
        var predictions = new double[Count];
        model.PredictInto(strided, predictions);
        AssertSameBits(model.Predict(x), predictions);
        boosted.PredictInto(strided, predictions);
        AssertSameBits(boosted.Predict(x), predictions);
    }

    [Fact]
    public void AModelWithCategoriesCannotBeSavedOrExplainedAsNumbers()
    {
        var x = Column(0, 1, 2);
        double[] y = [10, 0, 10];
        var tree = Tree(maxLeaves: 2).Fit(x, y, cancellationToken: Token);
        var boosted = TreeRegressors.BoostedTrees(1, 1, tree: Tree(maxLeaves: 2)).Fit(x, y, cancellationToken: Token);
        using var file = new MemoryStream();
        Assert.Contains("category", Assert.Throws<NotSupportedException>(() => boosted.Save(file)).Message, StringComparison.Ordinal);
        Assert.Equal(0, file.Length);
        foreach (var model in new IRegressionModel[] { tree, boosted })
        {
            Assert.Contains("categories", Assert.Throws<NotSupportedException>(() => TreeShap.Exact(model, x, x,
                cancellationToken: Token)).Message, StringComparison.Ordinal);

            // The general method that the message names works. The mean over the three rows is 20 / 3.
            var result = Shap.Exact(model, x, x, cancellationToken: Token);
            Assert.Equal(-20.0 / 3, result.GetValues(1)[0], 1e-12);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1.5)]
    [InlineData(2_147_483_648)]
    public void AValueThatIsNotACategoryFails(double value)
    {
        var tree = Tree(maxLeaves: 2);
        var plan = TreeRegressors.BoostedTrees(2, tree: tree);
        var classifier = TreeClassifiers.BoostedTrees(2, tree: tree);
        var (good, bad) = (Column(0, 1, 2, 3), Column(0, 1, 2, value));
        double[] y = [0, 1, 0, 1];

        // The invalid value is in the row that is held out.
        var holdout = Splits.FromAssignments([-1, -1, 0, 0]);
        var stopping = classifier.StopEarly(holdout);
        Check(() => tree.Fit(bad, y, cancellationToken: Token));
        Check(() => plan.Fit(bad, y, cancellationToken: Token));
        Check(() => plan.StopEarly(holdout).Fit(bad, y, cancellationToken: Token));
        Check(() => classifier.Fit(bad, y, cancellationToken: Token));
        Check(() => stopping.Fit(bad, y, cancellationToken: Token));
        var (one, many) = (tree.Fit(good, y, cancellationToken: Token), plan.Fit(good, y, cancellationToken: Token));
        var labels = classifier.Fit(good, y, cancellationToken: Token);
        Check(() => one.Predict(bad));
        Check(() => many.Predict(bad));
        Check(() => labels.PredictLogOdds(bad));
        Check(() => labels.CountNewCategories(bad));

        // A failed prediction writes nothing.
        double[] destination = [9, 9, 9, 9];
        Check(() => many.PredictInto(bad.AsReadOnlyTensorSpan(), destination));
        Check(() => one.PredictInto(bad.AsReadOnlyTensorSpan(), destination));
        Assert.Equal([9.0, 9, 9, 9], destination);

        // The largest number is a category.
        Assert.Equal(1, one.CountNewCategories(Column(int.MaxValue, -0.0)).RowCount);

        static void Check(Action action)
        {
            var error = Assert.Throws<ArgumentException>("features", action);
            Assert.Contains("Column 0 holds categories", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void InvalidMarksFail()
    {
        Assert.Throws<ArgumentNullException>("columns", () => new CategoryColumns(null!));
        Assert.Throws<ArgumentOutOfRangeException>("columns", () => new CategoryColumns([0, -1]));
        Assert.Throws<ArgumentException>("columns", () => new CategoryColumns([2, 0, 2]));
        Assert.Throws<ArgumentOutOfRangeException>("minRows", () => new CategoryColumns([0], minRows: 0));
        foreach (var invalid in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("shrinkage", () => new CategoryColumns([0], shrinkage: invalid));
        }

        Assert.Equal([0, 2], new CategoryColumns([2, 0]).Columns);
        var tree = Tree(maxLeaves: 2, columns: [1]);
        Assert.Throws<ArgumentException>("features", () => tree.Fit(Column(0, 1), [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features", () => TreeRegressors.BoostedTrees(tree: tree).Fit(Column(0, 1), [0, 1],
            cancellationToken: Token));
        Assert.Throws<ArgumentNullException>(() => Tree(maxLeaves: 2).Fit(Column(0, 1), [0, 1], cancellationToken: Token)
            .CountNewCategories(null!));
    }

    // Without limits for rare categories, unless the test sets them.
    private static RegressionTreeRegressor Tree(int maxLeaves, double shrinkage = 0, double l1Penalty = 0, double l2Penalty = 0,
        int[]? columns = null) => TreeRegressors.RegressionTree(maxLeaves, l1Penalty: l1Penalty, l2Penalty: l2Penalty,
            categories: new CategoryColumns(columns ?? [0], minRows: 1, shrinkage));

    // Two columns of categories, of which some are more common than others, and one of numbers. A target is 0, 1, 2 or 3 and
    // depends on all of them. One value in 10 is missing. The weights are whole numbers from 0.
    private static (double[] X, double[] Y, double[] Weights) MakeCategories(ref Philox random, int rows, int levels)
    {
        var x = new double[rows * 3];
        var y = new double[rows];
        var weights = new double[rows];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < 2; column++)
            {
                var draw = random.NextDouble();
                x[(row * 3) + column] = Math.Floor(levels * draw * Math.Sqrt(draw));
            }

            x[(row * 3) + 2] = Math.Floor(5 * random.NextDouble());
            y[row] = (x[row * 3] % 3 == 1 ? 1 : 0) + (x[(row * 3) + 1] % 4 < 2 ? 1 : 0) + (random.NextDouble() < 0.3 ? 1 : 0);
            weights[row] = row < 2 ? 1 : Math.Floor(4 * random.NextDouble());
            for (var column = 0; column < 3; column++)
            {
                if (random.NextDouble() < 0.1)
                {
                    x[(row * 3) + column] = Missing;
                }
            }
        }

        return (x, y, weights);
    }
}
