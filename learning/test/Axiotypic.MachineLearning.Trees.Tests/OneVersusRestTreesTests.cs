// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Checks boosted trees for several classes. OneVersusRestTests.fs has the example of the guide in F#.</summary>
public sealed class OneVersusRestTreesTests
{
    private static readonly string[] s_names = ["low", "middle", "high"];
    private static readonly ClassLabels s_bands = new(s_names);
    private static readonly Tensor<double> s_x = Column([.. Enumerable.Range(1, 60).Select(i => (double)i)]);

    // Every sixth row has the next class.
    private static readonly string[] s_y =
        [.. Enumerable.Range(1, 60).Select(i => s_names[((i - 1) / 20 + (i % 6 == 0 ? 1 : 0)) % 3])];

    private static readonly RegressionTreeRegressor s_tree = TreeRegressors.RegressionTree(maxLeaves: 3, minRowsPerLeaf: 5);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheExampleInTheGuide()
    {
        var plan = Classifiers.OneVersusRest(s_bands, TreeClassifiers.BoostedTrees(trees: 20, tree: s_tree));
        var model = plan.Fit(s_x, s_y, cancellationToken: Token);
        var places = Column([10, 30]);
        double[] expected = [0.775, 0.181, 0.044, 0.065, 0.748, 0.187];
        Assert.All(expected.Zip(model.PredictProbabilities(places).ToArray()),
            pair => Assert.Equal(pair.First, pair.Second, 5e-4));
        Assert.Equal(["low", "middle"], model.PredictLabels(places));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachModelEqualsTreesFittedAlone(bool weighted)
    {
        // The seed decides which rows each tree sees. Some features are missing.
        var x = s_x.ToArray();
        (x[7], x[31], x[32]) = (double.NaN, double.NaN, double.NaN);
        var features = Column(x);
        double[] weights = [.. Enumerable.Range(0, 60).Select(i => weighted ? i % 4 : 1.0)];
        var classifier = TreeClassifiers.BoostedTrees(trees: 15, tree: s_tree, rowShare: 0.6);
        var options = new FitOptions { Seed = 77, MaxDegreeOfParallelism = 2 };
        var model = Classifiers.OneVersusRest(s_bands, classifier).FitWeighted(features, s_y, weights, options, Token);
        Assert.True(model.AcceptsMissingFeatures);

        var scores = model.PredictLogOdds(features);
        for (var k = 0; k < 3; k++)
        {
            double[] targets = [.. s_y.Select(label => label == s_names[k] ? 1.0 : 0)];
            var alone = classifier.FitWeighted(features, targets, weights, options, Token).PredictLogOdds(features);
            Assert.Equal(alone, Enumerable.Range(0, 60).Select(row => scores[row, k]));
        }
    }

    [Fact]
    public void EachModelStopsAtItsOwnNumberOfTrees()
    {
        var plan = TreeClassifiers.BoostedTrees(trees: 200, tree: s_tree).StopEarly(Splits.Holdout(0.25), patience: 10);
        var model = Classifiers.OneVersusRest(s_bands, plan).Fit(s_x, s_y, new FitOptions { Seed = 5 }, Token);
        Assert.All(model.Models, one => Assert.InRange(one.TreeCount, 1, 199));
        Assert.True(model.Models.Select(one => one.TreeCount).Distinct().Count() > 1);
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);
}
