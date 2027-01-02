// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class TreeShapCategoryTests
{
    private const double Tolerance = 1e-11;
    private const double Missing = double.NaN;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OneSplitOnCategoriesExplainsEveryKindOfModel()
    {
        // Category 1 predicts 0 and the others 10, so the mean over the three rows is 20 / 3.
        var x = Column(0, 1, 2);
        double[] y = [10, 0, 10];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: new CategoryColumns([0], minRows: 1, shrinkage: 0));
        IRegressionModel[] models =
        [
            tree.Fit(x, y, cancellationToken: Token),
            TreeRegressors.BoostedTrees(1, 1, tree: tree).Fit(x, y, cancellationToken: Token),
        ];
        foreach (var model in models)
        {
            var result = TreeShap.Exact(model, x, x, cancellationToken: Token);
            Assert.Equal(20d / 3, result.BaseValue, Tolerance);
            Assert.Equal(10d / 3, result.Values[0, 0], Tolerance);
            Assert.Equal(-20d / 3, result.Values[1, 0], Tolerance);
            Assert.Equal(10d / 3, result.Values[2, 0], Tolerance);
        }

        // With p = 2/3, a label of 1 moves the log odds by 1 / p and a label of 0 by -1 / (1 - p). The moves cancel in the mean.
        var classifier = TreeClassifiers.BoostedTrees(1, 1, tree: tree).Fit(x, [1, 0, 1], cancellationToken: Token);
        var odds = TreeShap.ExactBinary(classifier, x, x, ShapOutput.LogOdds, cancellationToken: Token);
        Assert.Equal(Math.Log(2), odds.BaseValue, Tolerance);
        Assert.Equal(1.5, odds.Values[0, 0], Tolerance);
        Assert.Equal(-3, odds.Values[1, 0], Tolerance);
        Assert.Equal(1.5, odds.Values[2, 0], Tolerance);
    }

    [Fact]
    public void ASecondSplitOnAColumnKeepsTheCategoryOfTheSameRow()
    {
        // The first tree of the file sends 3 and 40 to a leaf of -5. Of the others, 7 reaches 2. A missing or new category
        // goes right and then left, to 1. The second tree adds 0.25 if feature 1 is at most 2.5 or missing, and otherwise 0.5.
        var model = SavedCategorySplitTests.LoadVersionTwo();
        var reference = Tensor.Create<double>([3, 0, 0], [1, 3]);
        var rows = Tensor.Create([7, 9, 0, Missing, 9, 0, 8, 9, 0, 40, 9, Missing], [4, 3]);
        var result = Check(model, reference, rows);
        Assert.Equal(0.25, result.BaseValue);
        Assert.Equal([7.0, 0.25, 0], result.GetValues(0).ToArray());
        Assert.Equal([6.0, 0.25, 0], result.GetValues(1).ToArray());
        Assert.Equal([6.0, 0.25, 0], result.GetValues(2).ToArray());
        Assert.Equal([0.0, 0.25, 0], result.GetValues(3).ToArray());
    }

    [Fact]
    public void RandomTreesThatRepeatNumbersAndCategoriesMatchTheListOfAllSubsets()
    {
        double largest = 0;
        for (var seed = 1UL; seed <= 60; seed++)
        {
            var random = new Philox(seed);
            var width = 2 + (int)(4 * random.NextDouble());
            var ensemble = MakeEnsemble(ref random, width, trees: 3, depth: 7);
            var (reference, rows) = (Sample(ref random, width, 5), Sample(ref random, width, 4));
            try
            {
                var regression = new BoostedTreesRegressionModel(ensemble, null);
                var result = Check(regression, reference, rows);
                CheckBinary(new BoostedTreesClassificationModel(ensemble, new LabelRule(), null), reference, rows);
                CheckTable(regression, reference, rows);

                // The same three trees one at a time, as single trees.
                foreach (var root in ensemble.Roots)
                {
                    var single = Single(ensemble, root);
                    Check(single, reference, rows);
                    CheckTable(single, reference, rows);
                }

                foreach (var value in result.Values)
                {
                    largest = Math.Max(largest, Math.Abs(value));
                }
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"Seed {seed} failed.", error);
            }
        }

        // Zeros must not pass.
        Assert.True(largest > 0.1, $"The largest contribution is {largest}.");
    }

    [Fact]
    public void FittedModelsWithNumbersAndCategoriesAddUpToTheirPredictions()
    {
        var (x, y, labels) = MakeMixed(400);
        var (reference, _, _) = MakeMixed(9, seed: 2);
        var rows = Tensor.Create([3, 0.9, 1, Missing, 0.1, 0, 77, 0.5, Missing, 5, Missing, 4], [4, 3]);
        var tree = Plan();
        var single = tree.Fit(x, y, cancellationToken: Token);
        var boosted = TreeRegressors.BoostedTrees(20, tree: tree).Fit(x, y, cancellationToken: Token);
        var classifier = TreeClassifiers.BoostedTrees(20, tree: tree).Fit(x, labels, cancellationToken: Token);
        Assert.Contains(single.Nodes.ToArray(), node => node.Set > 0);
        Assert.All(boosted.SplitCounts.ToArray(), count => Assert.True(count > 1));
        Assert.All(classifier.SplitCounts.ToArray(), count => Assert.True(count > 1));
        Check(single, reference, rows);
        CheckTable(single, reference, rows);
        CheckTable(boosted, reference, rows);
        CheckBinary(classifier, reference, rows);

        var before = Check(boosted, reference, rows);
        using var stream = new MemoryStream();
        boosted.Save(stream);
        stream.Position = 0;
        AssertSameResult(before, Check(BoostedTreesRegressionModel.Load(stream), reference, rows), 0);
    }

    [Fact]
    public void MissingNewAndPooledCategoriesTakeTheSameBranch()
    {
        // The model keeps 254 of the 300 categories. Those with one row are pooled.
        var codes = Enumerable.Range(0, 300).SelectMany(code => Enumerable.Repeat((double)code, code < 254 ? 2 : 1)).ToArray();
        double[] y = [.. codes.Select(code => code >= 254 ? 50 : code % 3)];
        double[] labels = [.. codes.Select(code => code >= 254 || code % 3 == 0 ? 1.0 : 0)];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 6, categories: new CategoryColumns([0], minRows: 1, shrinkage: 0));
        var boosted = TreeRegressors.BoostedTrees(3, tree: tree).Fit(Column(codes), y, cancellationToken: Token);
        var classifier = TreeClassifiers.BoostedTrees(3, tree: tree).Fit(Column(codes), labels, cancellationToken: Token);
        var single = tree.Fit(Column(codes), y, cancellationToken: Token);
        Assert.Contains(299, boosted.Categories[0].PooledCodes);

        var reference = Column(0, 1, 2, 3);
        var rows = Column(Missing, 9_999, int.MaxValue, 299, 4);
        Assert.Equal(2, boosted.CountNewCategories(rows).RowCount);
        foreach (var result in new[]
        {
            Check(single, reference, rows), Check(boosted, reference, rows), CheckBinary(classifier, reference, rows),
        })
        {
            for (var row = 1; row < 4; row++)
            {
                Assert.Equal(result.Values[0, 0], result.Values[row, 0]);
            }

            // A known category goes elsewhere.
            Assert.True(Math.Abs(result.Values[4, 0] - result.Values[0, 0]) > 0.1);
        }

        // The same holds when the reference has them.
        var turned = TreeShap.Exact(boosted, rows, reference, cancellationToken: Token);
        var missing = TreeShap.Exact(boosted, Column(Missing, Missing, Missing, Missing, 4), reference, cancellationToken: Token);
        AssertSameResult(missing, turned, 0);
    }

    [Fact]
    public void OtherCodesForTheSameCategoriesKeepTheContributions()
    {
        var (x, y, labels) = MakeMixed(400);
        var (reference, _, _) = MakeMixed(9, seed: 2);
        var (rows, _, _) = MakeMixed(6, seed: 3);
        var tree = Plan();
        var boosted = TreeRegressors.BoostedTrees(20, tree: tree);
        var classifier = TreeClassifiers.BoostedTrees(20, tree: tree);
        AssertSameResult(
            Check(tree.Fit(x, y, cancellationToken: Token), reference, rows),
            Check(tree.Fit(Recode(x), y, cancellationToken: Token), Recode(reference), Recode(rows)), Tolerance);
        AssertSameResult(
            Check(boosted.Fit(x, y, cancellationToken: Token), reference, rows),
            Check(boosted.Fit(Recode(x), y, cancellationToken: Token), Recode(reference), Recode(rows)), Tolerance);
        AssertSameResult(
            CheckBinary(classifier.Fit(x, labels, cancellationToken: Token), reference, rows),
            CheckBinary(classifier.Fit(Recode(x), labels, cancellationToken: Token), Recode(reference), Recode(rows)), Tolerance);

        // Changes the order of the codes in both columns of categories, and leaves gaps.
        static Tensor<double> Recode(Tensor<double> matrix)
        {
            double[] codes = [40, 7, 1_000_000, 0, 23, 11, 5];
            var values = matrix.ToArray();
            for (var i = 0; i < values.Length; i++)
            {
                if (i % 3 != 1 && !double.IsNaN(values[i]))
                {
                    values[i] = codes[(int)values[i]];
                }
            }

            return Tensor.Create(values, matrix.Lengths);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1.5)]
    [InlineData(2_147_483_648)]
    public void AValueThatIsNotACategoryNamesTheMatrixOfTheCaller(double value)
    {
        // No split uses column 1, but prediction refuses the value too.
        var x = Tensor.Create<double>([0, 5, 1, 5, 2, 5], [3, 2]);
        var bad = Tensor.Create([0, value], [1, 2]);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: new CategoryColumns([0, 1], minRows: 1, shrinkage: 0));
        var single = tree.Fit(x, [10, 0, 10], cancellationToken: Token);
        var boosted = TreeRegressors.BoostedTrees(1, tree: tree).Fit(x, [10, 0, 10], cancellationToken: Token);
        var classifier = TreeClassifiers.BoostedTrees(1, tree: tree).Fit(x, [1, 0, 1], cancellationToken: Token);
        Assert.Equal(0, boosted.SplitCounts[1]);
        Assert.Throws<ArgumentException>(() => boosted.Predict(bad));
        foreach (var model in new IRegressionModel[] { single, boosted })
        {
            Assert.Throws<ArgumentException>("rows", () => TreeShap.Exact(model, x, bad, cancellationToken: Token));
            Assert.Throws<ArgumentException>("reference", () => TreeShap.Exact(model, bad, x, cancellationToken: Token));
            Assert.Throws<ArgumentException>("rows", () => TreeShap.Interactions(model, x, bad, cancellationToken: Token));
            Assert.Throws<ArgumentException>("reference", () => TreeShap.Interactions(model, bad, x, cancellationToken: Token));
        }

        Assert.Throws<ArgumentException>("rows", () =>
            TreeShap.ExactBinary(classifier, x, bad, ShapOutput.LogOdds, cancellationToken: Token));
        Assert.Throws<ArgumentException>("reference", () =>
            TreeShap.ExactBinary(classifier, bad, x, ShapOutput.LogOdds, cancellationToken: Token));
    }

    [Fact]
    public void TheLimitsCountTheLookupForCategories()
    {
        // Each prediction reads two nodes. The rows take different branches, so the paired walk reads all three.
        const int Visits = 7;
        var model = ChainOfCategories(1);
        var numbers = new RegressionTreeModel(1, [new(2, 0, 1), new(1, 0), new(1, 1)]);
        var bytes = 2 * sizeof(double) + 3 * sizeof(int) + TreeShapWalk.WorkspaceBytes(new FittedTrees(model));
        Assert.Equal(IntPtr.Size, TreeShapWalk.WorkspaceBytes(new FittedTrees(model))
            - TreeShapWalk.WorkspaceBytes(new FittedTrees(numbers)));
        var limits = new TreeShapLimits { MaxEvaluations = 2, MaxNodeVisits = Visits, MaxBytes = bytes };
        ShapResult Run(TreeShapLimits budget) => TreeShap.Exact(model, Column(0), Column(1), budget, Token);
        Assert.Equal(Visits, Run(limits).NodeVisits);
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxNodeVisits = Visits - 1 }));
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxEvaluations = 1 }));
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxBytes = bytes - 1 }));
    }

    [Fact]
    public void CancellationInterruptsALongPathOfCategories()
    {
        const int Depth = 4096;
        var model = ChainOfCategories(Depth);
        var reference = Tensor.Create(new double[Depth], [1, Depth]).AsReadOnlyTensorSpan();
        var rows = Tensor.Create(Enumerable.Repeat(1d, Depth).ToArray(), [1, Depth]).AsReadOnlyTensorSpan();
        using var source = new CancellationTokenSource();
        var walk = new TreeShapWalk(new FittedTrees(model), reference, rows, int.MaxValue, source.Token);
        Assert.Equal(1, walk.Predict(rows, 0));
        var visits = walk.Visits;
        source.Cancel();
        try
        {
            walk.Explain(0, 1, new double[Depth]);
            Assert.Fail("The canceled walk finished the entire tree.");
        }
        catch (OperationCanceledException error)
        {
            Assert.Equal(source.Token, error.CancellationToken);
            Assert.InRange(walk.Visits, visits, visits + 1024);
        }
    }

    private static RegressionTreeRegressor Plan() => TreeRegressors.RegressionTree(maxLeaves: 10, minRowsPerLeaf: 5,
        categories: new CategoryColumns([0, 2], minRows: 5, shrinkage: 1));

    // Two columns of categories around one of numbers. Every category has an effect of its own, so no two means are equal. The
    // effect of the second column of categories depends on the number.
    private static (Tensor<double> X, double[] Y, double[] Labels) MakeMixed(int rows, ulong seed = 1)
    {
        double[] first = [0.3, 2.1, -1.4, 0.9, -0.2, 1.7, -2.3];
        double[] second = [1.2, -0.8, 0.5, -1.9, 2.6];
        var random = new Philox(seed);
        var x = new double[rows * 3];
        var y = new double[rows];
        var labels = new double[rows];
        for (var row = 0; row < rows; row++)
        {
            var (a, b) = ((int)(first.Length * random.NextDouble()), (int)(second.Length * random.NextDouble()));
            var number = random.NextDouble();
            y[row] = first[a] + (number > 0.5 ? second[b] : 0) + number + (0.2 * random.NextDouble());
            labels[row] = y[row] + (2 * random.NextDouble()) > 2 ? 1 : 0;
            x[3 * row] = random.NextDouble() < 0.05 ? Missing : a;
            x[3 * row + 1] = random.NextDouble() < 0.05 ? Missing : number;
            x[3 * row + 2] = random.NextDouble() < 0.05 ? Missing : b;
        }

        return (Tensor.Create(x, [rows, 3]), y, labels);
    }

    // Even columns hold categories. The codes are 0, 2, 4 and so on up to 14, and the last two are pooled.
    private static BoostedEnsemble MakeEnsemble(ref Philox random, int width, int trees, int depth)
    {
        const int Kept = 6;
        int[] codes = [0, 2, 4, 6, 8, 10, 12, 14];
        List<BoostedNode> nodes = [];
        List<CategoryBins> sets = [];
        var roots = new int[trees];
        for (var tree = 0; tree < trees; tree++)
        {
            roots[tree] = nodes.Count;
            nodes.Add(default);
            Grow(roots[tree], 0, ref random);
        }

        TrainingCategories[] columns = [.. Enumerable.Range(0, width).Where(column => column % 2 == 0)
            .Select(column => TrainingCategories.Restore(column, codes, [.. Enumerable.Range(0, Kept)]))];
        return new BoostedEnsemble(2, roots, [.. nodes], new double[width], [.. sets], new CategoryEncoder(width, columns));

        void Grow(int index, int level, ref Philox generator)
        {
            if (level == depth || (level > 1 && generator.NextDouble() < 0.3))
            {
                nodes[index] = new BoostedNode(2 * generator.NextDouble() - 1, 0, 0, false);
                return;
            }

            var left = nodes.Count;
            nodes.AddRange([default, default]);
            var column = (int)(width * generator.NextDouble());
            var missingLeft = generator.NextDouble() < 0.5;
            if (column % 2 == 0)
            {
                var set = new CategoryBins();
                for (var bin = 0; bin < Kept; bin++)
                {
                    set.Set(bin, generator.NextDouble() < 0.5);
                }

                set.Set(BinnedColumn.Missing, missingLeft);
                set.Set(TrainingCategories.New, missingLeft);
                sets.Add(set);
                nodes[index] = new BoostedNode(0, left, column, missingLeft, sets.Count);
            }
            else
            {
                nodes[index] = new BoostedNode(generator.NextDouble(), left, column, missingLeft);
            }

            Grow(left, level + 1, ref generator);
            Grow(left + 1, level + 1, ref generator);
        }
    }

    // One value in 10 is missing. The odd codes are new to the model.
    private static Tensor<double> Sample(ref Philox random, int width, int rows)
    {
        var values = new double[rows * width];
        for (var i = 0; i < values.Length; i++)
        {
            var value = random.NextDouble();
            values[i] = random.NextDouble() < 0.1 ? Missing : i % width % 2 == 0 ? Math.Floor(16 * value) : value;
        }

        return Tensor.Create(values, [rows, width]);
    }

    private static RegressionTreeModel Single(BoostedEnsemble ensemble, int root)
    {
        List<TreeNode> nodes = [default];
        List<CategoryBins> sets = [];
        Copy(root, 0);
        return new RegressionTreeModel([.. nodes], [.. sets], new CategoryEncoder(ensemble.FeatureCount, [.. ensemble.Categories]));

        void Copy(int from, int to)
        {
            var node = ensemble.Nodes[from];
            if (node.Left == 0)
            {
                nodes[to] = new TreeNode(1, node.Number);
                return;
            }

            var left = nodes.Count;
            nodes.AddRange([default, default]);
            if (node.Set > 0)
            {
                sets.Add(ensemble.CategorySets[node.Set - 1]);
            }

            nodes[to] = new TreeNode(2, 0, left, node.Column, node.Number, node.MissingLeft, Set: node.Set > 0 ? sets.Count : 0);
            Copy(node.Left, left);
            Copy(node.Left + 1, left + 1);
        }
    }

    // Category 0 of each column leads to a leaf of 0. A row reaches the last leaf, which is 1, if every category is 1.
    private static RegressionTreeModel ChainOfCategories(int depth)
    {
        var nodes = new TreeNode[2 * depth + 1];
        var sets = new CategoryBins[depth];
        for (var i = 0; i < depth; i++)
        {
            sets[i].Set(0, true);
            nodes[2 * i] = new TreeNode(depth + 1 - i, 0, 2 * i + 1, i, Set: i + 1);
            nodes[2 * i + 1] = new TreeNode(1, 0);
        }

        nodes[^1] = new TreeNode(1, 1);
        return new RegressionTreeModel(nodes, sets, new CategoryEncoder(depth,
            [.. Enumerable.Range(0, depth).Select(column => TrainingCategories.Restore(column, [0, 1], [0, 1]))]));
    }

    private static ShapResult Check(IRegressionModel model, Tensor<double> reference, Tensor<double> rows)
    {
        var result = TreeShap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal(ShapOutput.Prediction, result.Output);
        Assert.Null(result.PositiveLabel);
        SubsetValues.Check(model.Predict, reference, rows, result, Tolerance);
        return result;
    }

    private static ShapResult CheckBinary(BoostedTreesClassificationModel model, Tensor<double> reference, Tensor<double> rows)
    {
        var result = TreeShap.ExactBinary(model, reference, rows, ShapOutput.LogOdds, cancellationToken: Token);
        SubsetValues.Check(model.PredictLogOdds, reference, rows, result, Tolerance);
        return result;
    }

    private static void CheckTable(IRegressionModel model, Tensor<double> reference, Tensor<double> rows) =>
        TreeShapInteractionTests.CheckEveryCell(model, reference, rows);

    private static void AssertSameResult(ShapResult expected, ShapResult actual, double tolerance)
    {
        Assert.Equal(expected.BaseValue, actual.BaseValue, tolerance);
        Assert.Equal(expected.Predictions.Length, actual.Predictions.Length);
        for (var row = 0; row < expected.Predictions.Length; row++)
        {
            Assert.Equal(expected.Predictions[row], actual.Predictions[row], tolerance);
            for (var input = 0; input < expected.InputCount; input++)
            {
                Assert.Equal(expected.Values[row, input], actual.Values[row, input], tolerance);
            }
        }
    }
}
