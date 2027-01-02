// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class TreeShapClassifierTests
{
    private const double Tolerance = 1e-11;
    private static readonly RegressionTreeRegressor s_twoLeaves = TreeRegressors.RegressionTree(maxLeaves: 2);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The package guide and the documentation of the method show this example.
    [Fact]
    public void OneTreeOfTwoLeavesMovesTheLogOddsByTwo()
    {
        var x = Column(1, 2, 3, 4);
        var model = TreeClassifiers.BoostedTrees(1, 1, tree: s_twoLeaves).Fit(x, [0, 0, 1, 1], cancellationToken: Token);
        var result = Check(model, x, Column(1, 4));
        Assert.Equal(ShapOutput.LogOdds, result.Output);
        Assert.Equal(1, result.PositiveLabel);
        Assert.Equal(0, result.BaseValue);
        Assert.Equal([-2.0], result.GetValues(0).ToArray());
        Assert.Equal([2.0], result.GetValues(1).ToArray());
        Assert.Equal(6, result.EvaluationCount);
        // Six scores read two nodes each. Of eight pairs, four take the same branch and read two nodes. The others read three.
        Assert.Equal(12 + 4 * 2 + 4 * 3, result.NodeVisits);
    }

    [Fact]
    public void TheStartingLogOddsEnterTheBaseValueOnce()
    {
        // Three of four rows are positive, so the start is ln(3). A label of 1 moves the log odds by 1 / p = 4 / 3 and a label
        // of 0 by -1 / (1 - p) = -4.
        var x = Column(1, 2, 3, 4);
        var model = TreeClassifiers.BoostedTrees(1, 1, tree: s_twoLeaves).Fit(x, [0, 1, 1, 1], cancellationToken: Token);
        var result = Check(model, Column(1), Column(1, 4));
        Assert.Equal(Math.Log(3), model.StartingLogOdds, Tolerance);
        Assert.Equal(Math.Log(3) - 4, result.BaseValue, Tolerance);
        Assert.Equal(0, result.Values[0, 0]);
        Assert.Equal(16d / 3, result.Values[1, 0], Tolerance);
    }

    [Fact]
    public void AReversedPositiveLabelChangesEverySign()
    {
        var (x, labels) = MakeLabels(300);
        var (reference, _) = MakeData(8, 4);
        var rows = Rows(x, [3, 50, 120]);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 5);
        var plan = TreeClassifiers.BoostedTrees(15, tree: tree);
        var reversed = TreeClassifiers.BoostedTrees(15, tree: tree, labelRule: new LabelRule(positiveLabel: 0, negativeLabel: 1));
        var one = Check(plan.Fit(x, labels, cancellationToken: Token), reference, rows);
        var zero = Check(reversed.Fit(x, labels, cancellationToken: Token), reference, rows);
        Assert.Equal((1, 0), (one.PositiveLabel, zero.PositiveLabel));
        Assert.Equal(-one.BaseValue, zero.BaseValue, Tolerance);
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                Assert.Equal(-one.Values[row, column], zero.Values[row, column], Tolerance);
            }
        }

        Assert.True(Math.Abs(one.Values[0, 0]) > 0.1);
    }

    [Fact]
    public void AMissingOrNewCategoryCanKeepItsSignWhenThePositiveLabelIsReversed()
    {
        // The branches hold equal numbers of rows, so a missing value goes left in both fits. The left branch holds the category
        // with the lower mean, which depends on the positive label.
        var sites = Tensor.Create<double>([0, 1], [2, 1]);
        var rows = Tensor.Create<double>([0, 1, 2, double.NaN], [4, 1]);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: new CategoryColumns([0], minRows: 1, shrinkage: 0));
        Assert.Equal([-2, 2, -2, -2], Values(positive: 1));
        Assert.Equal([2, -2, -2, -2], Values(positive: 0));

        double[] Values(double positive)
        {
            var rule = new LabelRule(positiveLabel: positive, negativeLabel: 1 - positive);
            var model = TreeClassifiers.BoostedTrees(1, 1, tree: tree, labelRule: rule).Fit(sites, [0, 1], cancellationToken: Token);
            var result = Check(model, sites, rows);
            return [.. Enumerable.Range(0, 4).Select(row => Math.Round(result.Values[row, 0], 10))];
        }
    }

    [Fact]
    public void EarlyStoppingExplainsOnlyTheTreesThatTheModelKept()
    {
        var (x, labels) = MakeLabels(300);
        var holdout = Enumerable.Range(0, 300).Select(row => row % 3 == 0 ? 0 : -1).ToArray();
        var tree = TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 5);
        var stopped = TreeClassifiers.BoostedTrees(200, 0.3, tree: tree).StopEarly(Splits.FromAssignments(holdout), patience: 5)
            .Fit(x, labels, cancellationToken: Token);
        var kept = stopped.TreeCount;
        Assert.InRange(kept, 2, 190);
        Assert.True(Assert.IsType<EarlyStoppingClassificationReport>(stopped.EarlyStopping).Scores[0].Count > kept + 1);

        // A fit to the same rows with exactly that many trees gives the same answer. One more tree does not.
        int[] training = [.. Enumerable.Range(0, 300).Where(row => holdout[row] < 0)];
        var (reference, rows) = (Rows(x, [1, 2, 4, 5]), Rows(x, [0, 3]));
        var actual = Check(stopped, reference, rows);
        var same = Explain(kept);
        Assert.Equal(same.BaseValue, actual.BaseValue);
        Assert.Equal(same.GetValues(0).ToArray(), actual.GetValues(0).ToArray());
        Assert.Equal(same.GetValues(1).ToArray(), actual.GetValues(1).ToArray());
        Assert.Equal(same.NodeVisits, actual.NodeVisits);
        Assert.NotEqual(Explain(kept + 1).GetValues(0).ToArray(), actual.GetValues(0).ToArray());

        ShapResult Explain(int trees) => TreeShap.ExactBinary(TreeClassifiers.BoostedTrees(trees, 0.3, tree: tree)
            .Fit(Rows(x, training), [.. training.Select(row => labels[row])], cancellationToken: Token),
            reference, rows, ShapOutput.LogOdds, cancellationToken: Token);
    }

    [Fact]
    public void AModelThatKeptNoTreesUsesOnlyItsStart()
    {
        // The held-out rows contradict the training rows, so the first tree makes the score worse.
        var x = Column(1, 2, 3, 4, 1, 4);
        var model = TreeClassifiers.BoostedTrees(5, tree: s_twoLeaves).StopEarly(Splits.FromAssignments([-1, -1, -1, -1, 0, 0]), 2)
            .Fit(x, [0, 1, 1, 1, 1, 0], cancellationToken: Token);
        Assert.Equal(0, model.TreeCount);
        var result = Check(model, x, Column(1, double.NaN));
        Assert.Equal(Math.Log(3), result.BaseValue, Tolerance);
        Assert.Equal(0, result.Values[0, 0]);
        Assert.Equal(0, result.Values[1, 0]);
        Assert.Equal(0, result.NodeVisits);
    }

    [Fact]
    public void FittedClassifiersWithMissingValuesMatchTheListOfAllSubsets()
    {
        var (x, labels) = MakeLabels(300);
        var (reference, _) = MakeData(11, 4);
        var rows = Tensor.Create([0.1, 0.8, 0, double.NaN, double.NaN, 0.25, 1, 1, 0.9, double.NaN, 0.5, 0], [3, 4]);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 16, maxDepth: 6, minRowsPerLeaf: 3);
        var plan = TreeClassifiers.BoostedTrees(25, positiveWeight: 3, labelRule: new LabelRule(7, 2, threshold: 0.9), tree: tree);
        var model = plan.Fit(x, [.. labels.Select(label => label == 1 ? 7.0 : 2)], cancellationToken: Token);
        var result = Check(model, reference, rows);
        Assert.Equal(7, result.PositiveLabel);

        // The general method uses another walk through the subsets.
        var general = Shap.ExactBinary(model, reference, rows, ShapOutput.LogOdds, cancellationToken: Token);
        Assert.Equal(general.PositiveLabel, result.PositiveLabel);
        Assert.Equal(general.Output, result.Output);
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                Assert.Equal(general.Values[row, column], result.Values[row, column], Tolerance);
            }
        }
    }

    [Fact]
    public void TheLimitsStopTheCallAtTheNextUnit()
    {
        var x = Column(1, 2, 3, 4);
        var model = TreeClassifiers.BoostedTrees(1, 1, tree: s_twoLeaves).Fit(x, [0, 0, 1, 1], cancellationToken: Token);
        var bytes = 2 * sizeof(double) + 3 * sizeof(int) + TreeShapWalk.WorkspaceBytes(new FittedTrees(model.Ensemble));
        var limits = new TreeShapLimits { MaxEvaluations = 2, MaxNodeVisits = 7, MaxBytes = bytes };
        ShapResult Run(TreeShapLimits budget) =>
            TreeShap.ExactBinary(model, Column(1), Column(4), ShapOutput.LogOdds, budget, Token);
        Assert.Equal(7, Run(limits).NodeVisits);
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxNodeVisits = 6 }));
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxEvaluations = 1 }));
        Assert.Throws<NotSupportedException>(() => Run(limits with { MaxBytes = bytes - 1 }));
        Assert.Throws<ArgumentOutOfRangeException>("limits", () => Run(limits with { MaxNodeVisits = 0 }));
    }

    [Fact]
    public void InvalidRequestsFailWithoutAResult()
    {
        var x = Column(1, 2, 3, 4);
        double[] labels = [0, 0, 1, 1];
        var model = TreeClassifiers.BoostedTrees(1, 1, tree: s_twoLeaves).Fit(x, labels, cancellationToken: Token);
        ShapResult Run(IBinaryClassificationModel fit, Tensor<double> reference, Tensor<double> rows,
            ShapOutput output = ShapOutput.LogOdds) => TreeShap.ExactBinary(fit, reference, rows, output, cancellationToken: Token);
        Assert.Throws<ArgumentNullException>("model", () => Run(null!, x, x));
        Assert.Throws<ArgumentNullException>("reference", () => Run(model, null!, x));
        Assert.Throws<ArgumentNullException>("rows", () => Run(model, x, null!));
        Assert.Throws<ArgumentException>("reference", () => Run(model, Column(), x));
        Assert.Throws<ArgumentException>("rows", () => Run(model, x, Tensor.Create<double>([1, 2], [1, 2])));
        Assert.Throws<ArgumentException>("rows", () => Run(model, x, Column(double.PositiveInfinity)));

        // These contributions do not add up on the other scales.
        Assert.Contains("Shap.ExactBinary", Assert.Throws<ArgumentOutOfRangeException>("output", () =>
            Run(model, x, x, ShapOutput.Probability)).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>("output", () => Run(model, x, x, ShapOutput.Prediction));
        var logistic = Classifiers.Logistic(1).Fit(x, labels, cancellationToken: Token);
        Assert.Throws<NotSupportedException>(() => Run(logistic, x, x));

        using var source = new CancellationTokenSource();
        source.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() =>
            TreeShap.ExactBinary(model, x, x, ShapOutput.LogOdds, cancellationToken: source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
    }

    // The label depends on the first two columns, with noise, so that more trees do not always help.
    private static (Tensor<double> X, double[] Labels) MakeLabels(int rows)
    {
        var (x, y) = MakeData(rows, 4);
        var random = new Philox(1467);
        return (x, [.. y.Select(value => value + 2 * random.NextDouble() > 3.5 ? 1.0 : 0)]);
    }

    private static ShapResult Check(BoostedTreesClassificationModel model, Tensor<double> reference, Tensor<double> rows)
    {
        var result = TreeShap.ExactBinary(model, reference, rows, ShapOutput.LogOdds, cancellationToken: Token);
        SubsetValues.Check(model.PredictLogOdds, reference, rows, result, Tolerance);
        return result;
    }
}
