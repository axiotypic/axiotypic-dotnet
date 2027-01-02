// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class BinnedTableTests
{
    private static readonly FitOptions s_options = new() { Seed = 453, MaxDegreeOfParallelism = 3 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(BoostedTreesTests.Losses), MemberType = typeof(BoostedTreesTests))]
    public void ATableGivesTheSameRegressionModelAsAMatrix(string loss)
    {
        // The first column has more than 254 categories.
        var (x, y) = SavedCategorySplitTests.MakeCategories(3000);
        var plan = TreeRegressors.BoostedTrees(20, 0.17, Loss(loss), Tree(2, 0), rowShare: 0.7, columnShare: 0.7);
        var expected = plan.Fit(x, y, s_options, Token);
        Assert.NotEmpty(expected.Categories[0].PooledCodes);
        var table = Table(x, 0, 2);
        Assert.Equal((3000, 3), (table.RowCount, table.ColumnCount));
        Assert.Equal([0, 2], table.CategoryPositions);
        Assert.Equal(Save(expected.Save), Save(plan.FitTable(table, y, options: s_options, cancellationToken: Token).Save));
        Assert.Equal(Save(expected.Save), Save(plan.FitTable(table, y, options: new FitOptions { Seed = 453 },
            cancellationToken: Token).Save));

        // Weights would change which categories the matrix keeps, so mark the short column only.
        plan = TreeRegressors.BoostedTrees(20, 0.17, Loss(loss), Tree(2), rowShare: 0.7, columnShare: 0.7);
        table = Table(x, 2);
        double[] weights = [.. y.Select((_, row) => 0.5 + (row % 3))];
        Assert.Equal(Save(plan.FitWeighted(x, y, weights, s_options, Token).Save),
            Save(plan.FitTable(table, y, weights, options: s_options, cancellationToken: Token).Save));
        Assert.Equal(Save(plan.Fit(x, y, s_options, Token).Save),
            Save(plan.FitTable(table, y, [.. y.Select(_ => 1.0)], options: s_options, cancellationToken: Token).Save));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ATableGivesTheSameClassifierAsAMatrix(double positiveWeight)
    {
        var (x, y) = SavedCategorySplitTests.MakeCategories(3000);
        double[] labels = [.. y.Select(value => value > 3 ? 7.0 : 2)];
        var plan = TreeClassifiers.BoostedTrees(20, 0.2, labelRule: new LabelRule(7, 2), tree: Tree(2), rowShare: 0.7,
            columnShare: 0.7, positiveWeight: positiveWeight);
        var table = Table(x, 2);
        double[] weights = [.. y.Select((_, row) => 0.5 + (row % 3))];
        Assert.Equal(Save(plan.Fit(x, labels, s_options, Token).Save),
            Save(plan.FitTable(table, labels, options: s_options, cancellationToken: Token).Save));
        Assert.Equal(Save(plan.FitWeighted(x, labels, weights, s_options, Token).Save),
            Save(plan.FitTable(table, labels, weights, options: s_options, cancellationToken: Token).Save));
    }

    [Fact]
    public void ALongColumnGetsTheSameRangesAsInAMatrix()
    {
        // The sample of 65,536 rows misses every value in the second column, which then needs the other rows.
        const int Rows = 140_000;
        var random = new Philox(3);
        var sampled = new HashSet<int>(Enumerable.Range(0, 65_536).Select(i => (int)((long)i * Rows / 65_536)));
        var data = new double[Rows * 2];
        for (var row = 0; row < Rows; row++)
        {
            data[row * 2] = random.NextDouble() < 0.1 ? double.NaN : Math.Exp(5 * random.NextDouble());
            data[(row * 2) + 1] = sampled.Contains(row) ? double.NaN : random.NextDouble();
        }

        var x = Tensor.Create(data, [Rows, 2]);
        var workers = new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = Token };
        var expected = BinnedColumn.Create(x, workers);
        var actual = Table(x).Columns;
        for (var column = 0; column < 2; column++)
        {
            Assert.True(expected[column].Cuts.Length > 200);
            AssertSameBits(expected[column].Cuts, actual[column].Cuts);
            Assert.True(expected[column].Codes.AsSpan().SequenceEqual(actual[column].Codes));
        }
    }

    [Fact]
    public void WorkersCannotChangeATreeWithManyRows()
    {
        // Workers share a leaf of more than 65,536 rows, so the first leaves here need several blocks.
        const int Rows = 200_001;
        var random = new Philox(11);
        var data = new double[Rows * 2];
        var y = new double[Rows];
        var weights = new double[Rows];
        for (var row = 0; row < Rows; row++)
        {
            var (number, category) = (random.NextDouble(), (int)(random.NextDouble() * 9));
            data[row * 2] = random.NextDouble() < 0.1 ? double.NaN : number;
            data[(row * 2) + 1] = category;
            y[row] = (number > 0.2 ? 3 : 0) + (category % 3) + random.NextDouble();
            weights[row] = 0.5 + random.NextDouble();
        }

        var x = Tensor.Create(data, [Rows, 2]);
        var table = Table(x, 1);
        var plan = TreeRegressors.BoostedTrees(2, 0.3, tree: Tree(1), rowShare: 0.9);
        double[] labels = [.. y.Select(value => value > 3.5 ? 1.0 : 0)];

        // Two leaves keep a leaf that needs several blocks, so the order in which the blocks add up shows in its value.
        var classifier = TreeClassifiers.BoostedTrees(2, 0.3, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
        var numbers = Table(x);
        var one = new FitOptions { Seed = 453 };
        var expected = Save(plan.Fit(x, y, one, Token).Save);
        var expectedClassifier = Save(classifier.FitWeighted(x, labels, weights, one, Token).Save);
        foreach (var options in new[] { one, s_options })
        {
            Assert.Equal(expected, Save(plan.Fit(x, y, options, Token).Save));
            Assert.Equal(expected, Save(plan.FitTable(table, y, options: options, cancellationToken: Token).Save));
            Assert.Equal(expectedClassifier,
                Save(classifier.FitTable(numbers, labels, weights, options: options, cancellationToken: Token).Save));
        }

        // Find the mean of the rows that reach each leaf without the fitter. Shrinkage would move a leaf away from its mean.
        var tree = TreeRegressors.RegressionTree(maxLeaves: 12, categories: new CategoryColumns([1], minRows: 3, shrinkage: 0));
        var predictions = TreeRegressors.BoostedTrees(1, 1, tree: tree).FitTable(table, y, options: s_options,
            cancellationToken: Token).Predict(x);
        var leaves = y.Zip(predictions).GroupBy(pair => pair.Second).ToArray();
        Assert.Equal(12, leaves.Length);
        Assert.All(leaves, leaf => Assert.Equal(leaf.Average(pair => pair.First), leaf.Key, 1e-10));
    }

    [Fact]
    public void EachColumnCanHaveItsOwnType()
    {
        int[] values = [.. Enumerable.Range(0, 600).Select(row => row * 37 % 101)];
        var expected = Numbers([.. values.Select(value => (double)value)]);
        Same(Numbers([.. values.Select(value => (float)value)]));
        Same(Numbers([.. values.Select(value => (Half)value)]));
        Same(Numbers([.. values.Select(value => (byte)value)]));
        Same(Numbers([.. values.Select(value => (sbyte)value)]));
        Same(Numbers([.. values.Select(value => (short)value)]));
        Same(Numbers([.. values.Select(value => (ushort)value)]));
        Same(Numbers(values));
        Same(Numbers([.. values.Select(value => (long)value)]));
        Same(Numbers([.. values.Select(value => (decimal)value)]));
        Assert.Equal([0, 1, BinnedColumn.Missing], Numbers([1f, 2f, float.NaN]).Codes);

        // Codes 0 and 90 have the bins 0 and 1. The code -1 is missing.
        byte[] bins = [1, BinnedColumn.Missing, 0];
        Assert.Equal(bins, Categories<int>([90, -1, 0]).Codes);
        Assert.Equal(bins, Categories<sbyte>([90, -1, 0]).Codes);
        Assert.Equal(bins, Categories<short>([90, -1, 0]).Codes);
        Assert.Equal(bins, Categories<long>([90, -1, 0]).Codes);
        Assert.Equal([1, 0], Categories<byte>([200, 3]).Codes);
        Assert.Equal([1, 0], Categories<uint>([int.MaxValue, 3]).Codes);

        void Same(BinnedColumn actual)
        {
            Assert.Equal(expected.Cuts, actual.Cuts);
            Assert.Equal(expected.Codes, actual.Codes);
        }

        static BinnedColumn Numbers<T>(T[] column) where T : struct, INumberBase<T>
        {
            var builder = new BinnedTableBuilder(column.Length);
            builder.AddNumbers<T>(column, Token);
            return Assert.Single(builder.Build().Columns);
        }

        static BinnedColumn Categories<T>(T[] column) where T : struct, IBinaryInteger<T>
        {
            var builder = new BinnedTableBuilder(column.Length);
            builder.AddCategories<T>(column, Token);
            return Assert.Single(builder.Build().Columns);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EarlyStoppingOnATableKeepsTheSameModel(bool weighted)
    {
        var (x, y) = MakeShortColumns(900);
        var table = Table(x, 1, 2);
        double[]? weights = weighted ? [.. y.Select((_, row) => (double)(row % 4))] : null;
        var regressor = TreeRegressors.BoostedTrees(60, 0.3, tree: Tree(1, 2), rowShare: 0.8).StopEarly(Splits.Holdout(0.3), 5);
        var expected = weights is null ? regressor.Fit(x, y, s_options, Token)
            : regressor.FitWeighted(x, y, weights, s_options, Token);
        var progress = new BoostingProgress();
        var actual = regressor.FitTable(table, y, weights, progress, s_options, Token);
        Assert.InRange(actual.TreeCount, 1, 59);
        Assert.Equal(actual.TreeCount, progress.Read().RetainedTreeCount);
        Assert.Equal(Save(expected.Save), Save(actual.Save));
        Assert.Equal(expected.EarlyStopping!.HeldOutRows, actual.EarlyStopping!.HeldOutRows);
        Assert.True(expected.EarlyStopping.NewCategories.RowCount > 0);
        AssertSameCounts(expected.EarlyStopping.NewCategories, actual.EarlyStopping.NewCategories);

        double[] labels = [.. y.Select(value => value > 2.5 ? 1.0 : 0)];
        var classifier = TreeClassifiers.BoostedTrees(60, 0.3, tree: Tree(1, 2), rowShare: 0.8, positiveWeight: 2)
            .StopEarly(Splits.StratifiedHoldout(0.3, labels), 5, [ValidationScore.LogLoss, ValidationScore.AreaUnderRocCurve]);
        var expectedClassifier = weights is null ? classifier.Fit(x, labels, s_options, Token)
            : classifier.FitWeighted(x, labels, weights, s_options, Token);
        var actualClassifier = classifier.FitTable(table, labels, weights, options: s_options, cancellationToken: Token);
        Assert.True(actualClassifier.TreeCount > 0);
        Assert.Equal(Save(expectedClassifier.Save), Save(actualClassifier.Save));
        AssertSameCounts(expectedClassifier.EarlyStopping!.NewCategories, actualClassifier.EarlyStopping!.NewCategories);
    }

    // Every number in the data occurs in every fold, so sharing the ranges changes nothing. Some categories are rare.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 8)]
    [InlineData(true, 8)]
    public void ValidationOnATableGivesTheSameFoldsAsOnAMatrix(bool weighted, int workers)
    {
        var (x, y) = MakeShortColumns(900);
        double[] labels = [.. y.Select(value => value > 2.5 ? 1.0 : 0)];
        var table = Table(x, 1, 2);
        var options = s_options with { MaxDegreeOfParallelism = workers };
        var split = Splits.KFold(3);
        var tree = Tree(1, 2);
        var regressor = TreeRegressors.BoostedTrees(12, 0.3, tree: tree, rowShare: 0.8);
        var errors = Scores(ValidationScore.RootMeanSquaredError);
        Same(Validation.CrossValidate(errors, regressor, x, y, split, options, Token),
            regressor.CrossValidateTable(errors, table, y, split, options, Token), model => model.Save);
        var stopping = regressor.StopEarly(Splits.GroupHoldout(0.3, [.. y.Select((_, row) => row / 2)]), 4);
        Same(Validation.CrossValidate(errors, stopping, x, y, split, options, Token),
            stopping.CrossValidateTable(errors, table, y, split, options, Token), model => model.Save);

        var classifier = TreeClassifiers.BoostedTrees(12, 0.3, tree: tree, rowShare: 0.8, positiveWeight: 2);
        var losses = Scores(ValidationScore.LogLoss);
        Same(Validation.CrossValidate(losses, classifier, x, labels, split, options, Token),
            classifier.CrossValidateTable(losses, table, labels, split, options, Token), model => model.Save);
        var stoppingClassifier = classifier.StopEarly(Splits.Holdout(0.3), 4);
        Same(Validation.CrossValidate(losses, stoppingClassifier, x, labels, split, options, Token),
            stoppingClassifier.CrossValidateTable(losses, table, labels, split, options, Token), model => model.Save);

        // A holdout for labels is drawn again from the training rows of each fold.
        var stratified = classifier.StopEarly(Splits.StratifiedHoldout(0.3, labels), 4);
        var result = stratified.CrossValidateTable(losses, table, labels, split, options, Token);
        Assert.All(result.FoldModels, model => Assert.Equal(180, model.EarlyStopping!.HeldOutRows.Count));

        ValidationScores Scores(ValidationScore score)
        {
            var scores = new ValidationScores(score) { IncludeTrainingScores = true, IncludeTimings = true, KeepModels = true };
            return weighted ? scores.WithWeights([.. y.Select((_, row) => (double)(row % 4))]) : scores;
        }

        static void Same<TModel>(CrossValidationResult<TModel> expected, CrossValidationResult<TModel> actual,
            Func<TModel, Action<Stream, Axiotypic.Numerics.Serialization.SavedFileLimits?>> save)
        {
            Assert.Equal(expected.FoldAssignments, actual.FoldAssignments);
            AssertSameBits([.. expected.Predictions], [.. actual.Predictions]);
            AssertSameBits([.. expected.FoldScores, expected.PooledScore], [.. actual.FoldScores, actual.PooledScore]);
            AssertSameBits([.. expected.Metrics[0].TrainingScores.Select(score => score.Value)],
                [.. actual.Metrics[0].TrainingScores.Select(score => score.Value)]);
            Assert.Equal(expected.FoldModels.Select(model => Save(save(model))), actual.FoldModels.Select(model => Save(save(model))));
            Assert.Equal(3, actual.Timings.Count);
            Assert.Equal(expected.PositiveLabel, actual.PositiveLabel);
        }
    }

    [Fact]
    public void AFoldPredictsWhatItsModelPredictsWithSharedRanges()
    {
        // Every number is different, and the first column has more than 254 categories, some of them in one fold only.
        var (x, y) = SavedCategorySplitTests.MakeCategories(1500);
        var plan = TreeRegressors.BoostedTrees(15, 0.3, tree: Tree(0, 2));
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError) { KeepModels = true };
        var result = plan.CrossValidateTable(scores, Table(x, 0, 2), y, Splits.KFold(3), s_options, Token);
        for (var fold = 0; fold < 3; fold++)
        {
            int[] heldOut = [.. Enumerable.Range(0, 1500).Where(row => result.FoldAssignments[row] == fold)];
            AssertSameBits(result.FoldModels[fold].Predict(Rows(x, heldOut)), [.. heldOut.Select(row => result.Predictions[row])]);
        }
    }

    [Fact]
    public void AFoldRejectsAPredictionThatIsNotFiniteAsAModelDoes()
    {
        // Each tree adds a large leaf for one of the columns. Only the held-out row reaches both.
        var x = Tensor.Create<double>([0, 0, 1, 0, 0, 1, 1, 1], [4, 2]);
        double[] y = [-1.2e308, 1.2e308, 1.2e308, 0];
        var plan = TreeRegressors.BoostedTrees(2, 1, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
        var split = Splits.FromAssignments([-1, -1, -1, 0]);
        var expected = Assert.Throws<OverflowException>(() => Validation.CrossValidate(scores, plan, x, y, split, s_options, Token));
        var actual = Assert.Throws<OverflowException>(() => plan.CrossValidateTable(scores, Table(x), y, split, s_options, Token));
        Assert.Equal(expected.Message, actual.Message);
    }

    [Fact]
    public void RowsWithoutWeightDoNotTrain()
    {
        var (x, y) = MakeShortColumns(900);
        int[] kept = [.. Enumerable.Range(0, 900).Where(row => row % 3 != 0)];
        double[] weights = [.. y.Select((_, row) => row % 3 == 0 ? 0.0 : 1)];
        var plan = TreeRegressors.BoostedTrees(10, tree: Tree(1, 2));
        Assert.Equal(Save(plan.Fit(Rows(x, kept), [.. kept.Select(row => y[row])], s_options, Token).Save),
            Save(plan.FitTable(Table(x, 1, 2), y, weights, options: s_options, cancellationToken: Token).Save));
    }

    [Fact]
    public void AFitNeedsNoMoreMemoryThanItsGuideSays()
    {
        // The guide gives these sizes in bytes per row. Small objects and the trees need a little more.
        const int Rows = 100_000;
        var builder = new BinnedTableBuilder(Rows);
        var random = new Philox(5);
        float[] values = [.. Enumerable.Range(0, Rows).Select(_ => (float)random.NextDouble())];
        builder.AddNumbers<float>(values, Token);
        var table = builder.Build();
        double[] y = [.. values.Select(value => value > 0.4 ? 1.0 : 0)];
        double[] weights = [.. values.Select(value => 1.0 + value)];
        var regressor = TreeRegressors.BoostedTrees(3);
        var classifier = TreeClassifiers.BoostedTrees(3);
        AssertBytes(40, () => regressor.FitTable(table, y, cancellationToken: Token));
        AssertBytes(56, () => regressor.FitTable(table, y, weights, cancellationToken: Token));
        AssertBytes(72, () => classifier.FitTable(table, y, cancellationToken: Token));
        AssertBytes(96, () => classifier.FitTable(table, y, weights, cancellationToken: Token));

        // Counting positive rows more makes weights, and with them a fit with weights.
        var unequal = TreeClassifiers.BoostedTrees(3, positiveWeight: 4);
        AssertBytes(104, () => unequal.FitTable(table, y, cancellationToken: Token));
        AssertBytes(104, () => unequal.FitTable(table, y, weights, cancellationToken: Token));

        static void AssertBytes(double expected, Func<object> fit) =>
            Assert.InRange(AllocationCounter.Allocated(fit) / (double)Rows, expected - 1, expected + 1);
    }

    [Fact]
    public void AHeldOutRowNeedsNoMoreMemoryThanItsGuideSays()
    {
        // Two holdouts of a quarter and three quarters divide the rows with the same temporary lists. The difference is therefore
        // what a training row needs beyond a held-out one. A held-out row also has one byte while the fit counts new categories.
        const int Rows = 100_000;
        float[] values = [.. Enumerable.Range(0, Rows).Select(row => (float)(row * 7919L % 1009))];
        var builder = new BinnedTableBuilder(Rows);
        builder.AddNumbers<float>(values, Token);
        var table = builder.Build();
        double[] y = [.. values.Select(value => value > 400 ? 1.0 : 0)];
        AssertBytes(56, 20, share => TreeRegressors.BoostedTrees(1).StopEarly(Splits.Holdout(share))
            .FitTable(table, y, cancellationToken: Token));
        AssertBytes(88, 36, share => TreeClassifiers.BoostedTrees(1).StopEarly(Splits.Holdout(share))
            .FitTable(table, y, cancellationToken: Token));

        static void AssertBytes(int training, int heldOut, Func<double, object> fit)
        {
            var few = AllocationCounter.Allocated(() => fit(0.25)) / (double)Rows;
            var many = AllocationCounter.Allocated(() => fit(0.75)) / (double)Rows;
            Assert.InRange((few - many) / 0.5, training - heldOut - 2, training - heldOut + 1);

            // Dividing the rows makes lists that grow, so it allocates more than it needs at one time.
            Assert.InRange(few, 0, (0.75 * training) + (0.25 * heldOut) + 32);
        }
    }

    [Fact]
    public void ManyCategoriesNeedNoMoreMemoryThanTheGuideSays()
    {
        const int Rows = 100_000;
        int[] codes = [.. Enumerable.Range(0, Rows)];
        var allocated = AllocationCounter.Allocated(() => TrainingCategories.Learn(0, codes, [], Token)) / (double)Rows;

        // Most of this is in use at the same time. The list of pooled codes comes after the ranking.
        Assert.InRange(allocated, 37, 48);
    }

    [Fact]
    public void FoldsDoNotCopyTheTable()
    {
        // With 64 more columns, one copy of the training rows would need 64 × 2/3 more bytes per row in each fold.
        const int Rows = 30_000;
        float[] values = [.. Enumerable.Range(0, Rows).Select(row => (float)(row * 7919L % 1000))];
        double[] y = [.. values.Select(value => value > 400 ? 1.0 : 0)];
        var (narrow, wide) = (Validate(1), Validate(65));
        Assert.InRange(wide - narrow, -8, 8);

        double Validate(int columns)
        {
            var builder = new BinnedTableBuilder(Rows);
            for (var column = 0; column < columns; column++)
            {
                builder.AddNumbers<float>(values, Token);
            }

            var table = builder.Build();
            var plan = TreeRegressors.BoostedTrees(2, tree: TreeRegressors.RegressionTree(maxLeaves: 2));
            var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
            return AllocationCounter.Allocated(() => plan.CrossValidateTable(scores, table, y, Splits.KFold(3),
                cancellationToken: Token)) / (double)Rows;
        }
    }

    // It needs 2.3 GB and bins 2.2 billion values, which is too much for every run of the tests.
    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void ATableCanHoldMoreValuesThanAnArray()
    {
        const int Rows = 2_000_000;
        const int Columns = 1_100;
        Assert.True((long)Rows * Columns > int.MaxValue);
        var builder = new BinnedTableBuilder(Rows, maxDegreeOfParallelism: 4);
        var random = new Philox(31);
        var noise = new byte[Rows];
        var signal = new byte[Rows];
        for (var row = 0; row < Rows; row++)
        {
            noise[row] = (byte)(200 * random.NextDouble());
            signal[row] = (byte)(200 * random.NextDouble());
        }

        for (var column = 0; column < Columns; column++)
        {
            builder.AddNumbers<byte>(column == Columns - 1 ? signal : noise, Token);
        }

        // The last column decides the targets. Its values come after the first 2³¹ in the table.
        var model = TreeRegressors.BoostedTrees(1, 1, tree: TreeRegressors.RegressionTree(maxLeaves: 2))
            .FitTable(builder.Build(), [.. signal.Select(value => value < 70 ? -3.0 : 5)],
                options: new FitOptions { MaxDegreeOfParallelism = 8 }, cancellationToken: Token);
        Assert.Equal(1, model.SplitCounts[^1]);
        var query = new double[2 * Columns];
        (query[Columns - 1], query[^1]) = (69, 70);
        AssertClose([-3, 5], model.Predict(Tensor.Create(query, [2, Columns])), 1e-9);
    }

    // It needs 4.3 GB, which is too much for every run of the tests.
    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void AColumnCanBeNearlyAsLongAsTheLongestArray()
    {
        // The last block starts fewer rows than its own length before the largest int.
        const int Rows = 2_147_000_000;
        var values = new byte[Rows];
        (values[0], values[^1]) = (1, 1);
        var builder = new BinnedTableBuilder(Rows, maxDegreeOfParallelism: 8);
        builder.AddNumbers<byte>(values, Token);
        var column = Assert.Single(builder.Build().Columns);
        Assert.Equal(column.Codes[0], column.Codes[^1]);
        Assert.NotEqual(column.Codes[0], column.Codes[1]);
        Assert.Equal(column.Codes[1], column.Codes[^2]);
    }

    [Fact]
    public void ACallerCannotChangeTheCategoryPositions()
    {
        var builder = new BinnedTableBuilder(2);
        builder.AddNumbers<double>([1, 2], Token);
        builder.AddCategories<int>([0, 1], Token);
        var positions = builder.Build().CategoryPositions;
        Assert.Equal([1], positions);
        Assert.Throws<NotSupportedException>(() => ((ICollection)positions).SyncRoot);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)positions)[0] = 0);
    }

    [Theory]
    [InlineData(254)]
    [InlineData(260)]
    public void OnlyAColumnWithABinForEachCategoryKnowsWhichAreNew(int categories)
    {
        // Each row has a category of its own, so the training rows have none of the held-out ones.
        var builder = new BinnedTableBuilder(categories);
        builder.AddCategories<int>([.. Enumerable.Range(0, categories)], Token);
        var table = builder.Build();
        double[] y = [.. Enumerable.Range(0, categories).Select(row => row % 2.0)];
        var regression = TreeRegressors.BoostedTrees(2, tree: Tree(0)).StopEarly(Splits.Holdout(0.5))
            .FitTable(table, y, options: s_options, cancellationToken: Token);
        var classification = TreeClassifiers.BoostedTrees(2, tree: Tree(0)).StopEarly(Splits.Holdout(0.5))
            .FitTable(table, y, options: s_options, cancellationToken: Token);
        var (isNew, known) = categories > 254 ? (0, categories) : (categories / 2, categories / 2);
        Assert.Equal((isNew, known), (regression.EarlyStopping!.NewCategories.RowCount, regression.Categories[0].Codes.Count));
        Assert.Equal((isNew, known),
            (classification.EarlyStopping!.NewCategories.RowCount, classification.Categories[0].Codes.Count));
    }

    [Fact]
    public void InvalidColumnsAreRejectedByTheirPosition()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BinnedTableBuilder(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BinnedTableBuilder(1, 0));
        var builder = new BinnedTableBuilder(2);
        Assert.Throws<InvalidOperationException>(builder.Build);
        builder.AddNumbers<double>([1, 2], Token);
        AssertSays("Column 1 has 3 rows, but the table has 2", () => builder.AddNumbers<double>([1, 2, 3], Token));
        AssertSays("Column 1 has 1 rows, but the table has 2", () => builder.AddCategories<int>([1], Token));
        foreach (var infinite in (double[])[double.PositiveInfinity, double.NegativeInfinity])
        {
            Assert.Throws<ArgumentException>(() => builder.AddNumbers<double>([1, infinite], Token));
            Assert.Throws<ArgumentException>(() => builder.AddNumbers<float>([1, (float)infinite], Token));
        }

        AssertSays("Column 1 has the category -2 at row 1", () => builder.AddCategories<int>([1, -2], Token));
        AssertSays("Column 1 has the category -7 at row 0", () => builder.AddCategories<sbyte>([-7, 2], Token));
        AssertSays("Column 1 has the category 2147483648 at row 1", () => builder.AddCategories<uint>([1, 1u << 31], Token));
        AssertSays("Column 1 has the category -4294967297 at row 1", () => builder.AddCategories<long>([1, -4294967297], Token));

        // A column that failed is not in the table, and a table does not change when the builder does.
        Assert.Equal(1, builder.ColumnCount);
        var table = builder.Build();
        builder.AddCategories<int>([4, -1], Token);
        Assert.Equal((1, 2), (table.ColumnCount, builder.Build().ColumnCount));
    }

    [Fact]
    public void AFitRejectsDataThatDoNotSuitTheTable()
    {
        var (x, y) = MakeShortColumns(60);
        double[] labels = [.. y.Select((_, row) => (double)(row % 2))];
        var table = Table(x, 1);
        var regressor = TreeRegressors.BoostedTrees(2, tree: Tree(1));
        var classifier = TreeClassifiers.BoostedTrees(2, tree: Tree(1));
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
        var split = Splits.KFold(3);
        AssertSays("The plan marks the category columns [], but the table has [1]",
            () => TreeRegressors.BoostedTrees(2).FitTable(table, y, cancellationToken: Token));
        AssertSays("The plan marks the category columns [1, 2], but the table has [1]",
            () => TreeRegressors.BoostedTrees(2, tree: Tree(1, 2)).CrossValidateTable(scores, table, y, split, cancellationToken: Token));
        AssertSays("The table has 60 rows, but there are 59 targets",
            () => regressor.FitTable(table, y[..59], cancellationToken: Token));
        AssertSays("The table has 60 rows, but there are 59 targets",
            () => classifier.StopEarly(Splits.Holdout(0.5)).FitTable(table, labels[..59], cancellationToken: Token));
        AssertSays("Supply one weight for each row", () => regressor.FitTable(table, y, [1, 2], cancellationToken: Token));
        AssertSays("Target at row 3 must be finite",
            () => regressor.CrossValidateTable(scores, table, [.. y.Select((value, row) => row == 3 ? double.NaN : value)], split,
                cancellationToken: Token));
        AssertSays("Every training row has the label 0",
            () => classifier.FitTable(table, labels, [.. labels.Select(label => 1 - label)], cancellationToken: Token));
        AssertSays("Target at row 0 must be 0 or 1", () => classifier.FitTable(table, y, cancellationToken: Token));
        AssertSays("The split is for 59 rows", () => regressor.StopEarly(Splits.GroupHoldout(0.5, y[..59]))
            .FitTable(table, y, cancellationToken: Token));
        var ranked = classifier.StopEarly(Splits.Holdout(0.5), scores: [ValidationScore.AveragePrecision]);
        var unweighted = classifier.StopEarly(Splits.Holdout(0.5), scores: [new ValidationScore("own", (_, _) => 1, BestScore.Largest)]);
        Assert.True(ranked.AcceptsWeights);
        Assert.Throws<NotSupportedException>(() => unweighted.FitTable(table, labels, labels, cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() => unweighted.CrossValidateTable(
            new ValidationScores(ValidationScore.LogLoss).WithWeights([.. labels.Select(_ => 2.0)]), table, labels, split,
            cancellationToken: Token));

        // A call that fails these checks leaves the monitor free for another.
        var progress = new BoostingProgress();
        Assert.Throws<ArgumentException>(() => regressor.FitTable(table, y[..59], progress: progress, cancellationToken: Token));
        regressor.FitTable(table, y, progress: progress, cancellationToken: Token);
        Assert.Equal(2, progress.Read().CompletedTrees);
        Assert.Throws<InvalidOperationException>(() => regressor.FitTable(table, y, progress: progress, cancellationToken: Token));
    }

    [Fact]
    public void EveryStepCanBeCanceled()
    {
        var canceled = new CancellationToken(true);
        var builder = new BinnedTableBuilder(60);
        Assert.Throws<OperationCanceledException>(() => builder.AddNumbers<double>(new double[60], canceled));
        Assert.Throws<OperationCanceledException>(() => builder.AddCategories<int>(new int[60], canceled));
        Assert.Equal(0, builder.ColumnCount);
        var (x, y) = MakeShortColumns(60);
        var table = Table(x);
        var plan = TreeRegressors.BoostedTrees(1000);
        Assert.Throws<OperationCanceledException>(() => plan.FitTable(table, y, cancellationToken: canceled));
        Assert.Throws<OperationCanceledException>(() => plan.CrossValidateTable(
            new ValidationScores(ValidationScore.RootMeanSquaredError), table, y, Splits.KFold(3), cancellationToken: canceled));

        // The third score cancels the rest of the trees.
        using var source = new CancellationTokenSource();
        var calls = 0;
        var score = new ValidationScore("canceling", (_, _) =>
        {
            if (++calls == 3)
            {
                source.Cancel();
            }

            return -calls;
        }, BestScore.Smallest);
        Assert.Throws<OperationCanceledException>(() => plan.StopEarly(Splits.Holdout(0.5), scores: [score])
            .FitTable(table, y, cancellationToken: source.Token));
        Assert.Equal(3, calls);
    }

    [Fact]
    public void ACanceledColumnNeedsNoMemoryForItsRows()
    {
        const int Rows = 1_000_000;
        var canceled = new CancellationToken(true);
        var numbers = new double[Rows];
        var codes = new int[Rows];
        AssertSmall(builder => builder.AddNumbers<double>(numbers, canceled));
        AssertSmall(builder => builder.AddCategories<int>(codes, canceled));

        // The passes over the codes check the token too, whether the codes are close together or far apart.
        foreach (var largest in new[] { 1, int.MaxValue })
        {
            codes[^1] = largest;
            Assert.InRange(AllocationCounter.Allocated(() => Assert.Throws<OperationCanceledException>(
                () => TrainingCategories.Learn(0, codes, [], canceled))), 0, 65_536);
        }

        static void AssertSmall(Action<BinnedTableBuilder> add) => Assert.InRange(AllocationCounter.Allocated(
            () => new BinnedTableBuilder(Rows),
            builder => Assert.Throws<OperationCanceledException>(() => add(builder))), 0, 65_536);
    }

    private static RegressionTreeRegressor Tree(params int[] categories) => TreeRegressors.RegressionTree(maxLeaves: 12,
        minRowsPerLeaf: 5, categories: categories.Length == 0 ? null : new CategoryColumns(categories, minRows: 3, shrinkage: 1));

    private static BinnedTable Table(Tensor<double> x, params int[] categories)
    {
        var rows = (int)x.Lengths[0];
        var builder = new BinnedTableBuilder(rows, maxDegreeOfParallelism: 2);
        for (var column = 0; column < x.Lengths[1]; column++)
        {
            double[] values = [.. Enumerable.Range(0, rows).Select(row => x[row, column])];
            if (categories.Contains(column))
            {
                builder.AddCategories<int>([.. values.Select(value => double.IsNaN(value) ? -1 : (int)value)], Token);
            }
            else
            {
                builder.AddNumbers<double>(values, Token);
            }
        }

        return builder.Build();
    }

    // A number with 9 values, and two columns of categories. Every tenth row has a category that few other rows have.
    private static (Tensor<double> X, double[] Y) MakeShortColumns(int rows)
    {
        var random = new Philox(77);
        var x = new double[rows * 3];
        var y = new double[rows];
        for (var row = 0; row < rows; row++)
        {
            var values = x.AsSpan(row * 3, 3);
            values[0] = Math.Floor(9 * random.NextDouble());
            values[1] = row % 10 == 0 ? 1000 + Math.Floor(150 * random.NextDouble()) : Math.Floor(12 * random.NextDouble());
            values[2] = Math.Floor(5 * random.NextDouble());
            y[row] = (values[0] / 4) + (values[1] % 3) + (values[2] is 1 or 3 ? 1 : 0) + random.NextDouble();
            foreach (ref var value in values)
            {
                value = random.NextDouble() < 0.05 ? double.NaN : value;
            }
        }

        return (Tensor.Create(x, [rows, 3]), y);
    }

    private static byte[] Save(Action<Stream, Axiotypic.Numerics.Serialization.SavedFileLimits?> save)
    {
        using var stream = new MemoryStream();
        save(stream, null);
        return stream.ToArray();
    }

    private static void AssertSameCounts(NewCategoryCounts expected, NewCategoryCounts actual)
    {
        Assert.Equal(expected.RowCount, actual.RowCount);
        Assert.Equal(expected.ByColumn, actual.ByColumn);
    }

    private static void AssertSays(string text, Action action) =>
        Assert.Contains(text, Assert.ThrowsAny<ArgumentException>(action).Message, StringComparison.Ordinal);
}
