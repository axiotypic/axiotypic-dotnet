// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Checks the numbers that the package guide gives for small data sets, single trees and corrected
/// probabilities. BoostedTreesTests.fs has the same examples in F#.</summary>
public sealed class GuideExampleTests
{
    // One label in six goes against the pattern that the last 20 of 60 rows are positive.
    private static readonly Tensor<double> s_x = Column([.. Enumerable.Range(1, 60).Select(i => (double)i)]);
    private static readonly double[] s_labels = [.. Enumerable.Range(1, 60).Select(i => (i > 40) != (i % 6 == 0) ? 1.0 : 0.0)];
    private static readonly RegressionTreeRegressor s_small = TreeRegressors.RegressionTree(maxLeaves: 2, minRowsPerLeaf: 5);
    private static readonly ValidationScores s_logLoss = new(ValidationScore.LogLoss);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheDefaultsCanDoWorseThanIgnoringTheFeatures()
    {
        IBinaryClassifier<IBinaryClassificationModel>[] plans =
            [Classifiers.PositiveShare(), TreeClassifiers.BoostedTrees(), TreeClassifiers.BoostedTrees(trees: 20, tree: s_small)];
        var search = Validation.SelectBest(s_logLoss, plans, s_x, s_labels, Splits.StratifiedKFold(5, s_labels),
            new FitOptions { Seed = 1 }, Token);
        AssertClose([0.659, 2.551, 0.515], [.. search.Scores.Select(score => score.PooledScore)]);
        Assert.Equal(2, search.BestIndex);
    }

    [Fact]
    public void ATableTakesOneTypedColumnAtATime()
    {
        float[] ages = [1, 2, 3, 4, 5, float.NaN];
        sbyte[] sites = [0, 1, 0, 1, 0, -1];
        double[] y = [0, 10, 0, 10, 0, 10];
        var builder = new BinnedTableBuilder(rowCount: 6);
        builder.AddNumbers<float>(ages, Token);
        builder.AddCategories<sbyte>(sites, Token);
        var table = builder.Build();
        var categories = new CategoryColumns([1], minRows: 1, shrinkage: 0);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: categories);
        var plan = TreeRegressors.BoostedTrees(trees: 1, learningRate: 1, tree: tree);
        var model = plan.FitTable(table, y, cancellationToken: Token);
        Assert.Equal([0.0, 10], model.Predict(Tensor.Create<double>([9, 0, 9, 1], [2, 2])));
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
        Assert.Equal(3, plan.CrossValidateTable(scores, table, y, Splits.KFold(3), cancellationToken: Token).FoldScores.Count);
    }

    [Fact]
    public void ASingleTreeGivesTheShareOfPositives()
    {
        // An uneven split, so that the overall share p = 0.4 differs from 0.5
        var x = Column([1, 2, 3, 4, 5]);
        double[] labels = [0, 0, 0, 1, 1];
        Assert.Equal(labels, TreeRegressors.RegressionTree(maxLeaves: 2).Fit(x, labels, cancellationToken: Token).Predict(x));

        foreach (var m in new[] { 1.0, 3 })
        {
            // (k + m p) / (n + m), with k = 0 of n = 3 on the left and k = 2 of n = 2 on the right
            var tree = TreeRegressors.RegressionTree(maxLeaves: 2, l2Penalty: m);
            var (left, right) = (m * 0.4 / (3 + m), (2 + (m * 0.4)) / (2 + m));
            var smoothed = TreeRegressors.BoostedTrees(trees: 1, learningRate: 1, tree: tree)
                .Fit(x, labels, cancellationToken: Token).Predict(x);
            AssertClose([left, left, left, right, right], smoothed, 1e-15);

            // Alone, the tree moves each share toward 0.
            AssertClose([0, 0, 0, 2 / (2 + m), 2 / (2 + m)], tree.Fit(x, labels, cancellationToken: Token).Predict(x), 1e-15);
        }

        // Other labels fit too, but do not give probabilities.
        Assert.Equal([1, 1, 1, 2, 2],
            TreeRegressors.RegressionTree(maxLeaves: 2).Fit(x, [1, 1, 1, 2, 2], cancellationToken: Token).Predict(x));
    }

    [Fact]
    public void HeldOutPredictionsCorrectTheProbabilitiesOfWeightedTrees()
    {
        var weighted = TreeClassifiers.BoostedTrees(trees: 20, positiveWeight: 3, tree: s_small);
        var heldOut = Validation.SelectBest(s_logLoss, [weighted], s_x, s_labels, Splits.StratifiedKFold(5, s_labels),
            new FitOptions { Seed = 1 }, Token);
        var correction = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(penalty: 1e-6))
            .Fit(Column([.. heldOut.Predictions.Select(LogOdds)]), s_labels, cancellationToken: Token);
        Assert.Equal(1.173, correction.Model.Slopes[0], 5e-4);

        var rows = Column([5, 55]);
        AssertClose([0.266, 0.880], heldOut.Model.PredictProbabilities(rows));
        AssertClose([0.127, 0.717], Correct(rows));
        Assert.Equal(0.552, heldOut.Model.PredictProbabilities(s_x).Average(), 5e-4);
        Assert.Equal(0.367, Correct(s_x).Average(), 5e-4);
        Assert.Equal(0.367, s_labels.Average(), 5e-4);

        double[] Correct(Tensor<double> x) => correction.PredictProbabilities(Column(heldOut.Model.PredictLogOdds(x)));
    }

    private static double LogOdds(double p)
    {
        p = Math.Clamp(p, 1e-12, 1 - 1e-12);
        return Math.Log(p / (1 - p));
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    // The guide gives three decimals.
    private static void AssertClose(double[] expected, double[] actual, double tolerance = 5.0001e-4)
    {
        Assert.Equal(expected.Length, actual.Length);
        Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, tolerance));
    }
}
