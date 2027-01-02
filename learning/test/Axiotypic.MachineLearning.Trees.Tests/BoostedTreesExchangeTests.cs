// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>The C# half of a check that boosted trees saved in one language predict the same in the other.</summary>
/// <remarks>
/// <c>BoostedTreesTests.fs</c> in the F# test project starts each test here in a new process, and gives both languages one
/// folder. The files in it are <c>*.trees</c>, and <c>*.bits</c> for the predictions of the model before it was saved. For a
/// classifier these are what <c>Results</c> lists.
/// Run alone, each test uses its own folder and does both halves.
/// </remarks>
public sealed class BoostedTreesExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_TREES_EXCHANGE";

    private static readonly string[] s_names = ["squared", "huber", "absolute", "categories"];
    private static readonly string[] s_classifiers = ["classifier", "classifier-categories"];

    [Fact]
    public void Save() => InFolder(folder =>
    {
        SaveAll(folder);
        Assert.Equal(12, Directory.GetFiles(folder).Length);
    });

    [Fact]
    public void Load() => InFolder(folder =>
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is null)
        {
            SaveAll(folder);
        }

        foreach (var name in s_names)
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".trees"));
            var model = BoostedTreesRegressionModel.Load(file);
            Assert.True(model.TreeCount > 1);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(model.Predict(NewRows(name))));
            Assert.Equal(name == "categories" ? 1 : 0, model.Categories.Count);
        }

        foreach (var name in s_classifiers)
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".trees"));
            var model = BoostedTreesClassificationModel.Load(file);
            Assert.True(model.TreeCount > 1);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(Results(model, NewRows(name))));
            Assert.Equal(HasCategories(name) ? 1 : 0, model.Categories.Count);
            Assert.Equal(HasCategories(name), model.CountNewCategories(NewRows(name)).RowCount > 0);

            // The writer chose the probability of the first row as the threshold. A tie gives the negative label, which is 7.
            var rule = model.LabelRule;
            Assert.Equal((2, 7, false), (rule.PositiveLabel, rule.NegativeLabel, rule.TieIsPositive));
            Assert.Equal(rule.Threshold, model.PredictProbabilities(NewRows(name))[0]);
            var labels = model.PredictLabels(NewRows(name));
            Assert.Equal(7, labels[0]);
            Assert.Contains(2, labels);
        }
    });

    private static void SaveAll(string folder)
    {
        var (x, y) = MakeData(200, 3);
        foreach (var name in s_names)
        {
            var hasCategories = name == "categories";
            var tree = TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 5,
                categories: hasCategories ? new CategoryColumns([0], minRows: 5) : null);
            var model = TreeRegressors.BoostedTrees(50, 0.07, Loss(hasCategories ? "squared" : name), tree, rowShare: 0.8,
                columnShare: 0.7).StopEarly(Splits.Holdout(0.25)).Fit(hasCategories ? WithCategories(x, 6) : x, y);
            using (var file = File.Create(Path.Combine(folder, name + ".trees")))
            {
                model.Save(file);
            }

            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(model.Predict(NewRows(name))));
        }

        double[] labels = [.. y.Select(value => value > y.Average() ? 2.0 : 7)];
        foreach (var name in s_classifiers)
        {
            // The rule does not change the trees, so a second fit with the same seed ties with the first at the threshold.
            var threshold = Fit(0.5).PredictProbabilities(NewRows(name))[0];
            var model = Fit(threshold);
            Assert.InRange(model.TreeCount, 2, 179); // Early stopping dropped trees.
            using (var file = File.Create(Path.Combine(folder, name + ".trees")))
            {
                model.Save(file);
            }

            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(Results(model, NewRows(name))));

            BoostedTreesClassificationModel Fit(double threshold)
            {
                var tree = TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 5,
                    categories: HasCategories(name) ? new CategoryColumns([0], minRows: 5) : null);
                return TreeClassifiers.BoostedTrees(200, 0.07, labelRule: new LabelRule(2, 7, threshold, tieIsPositive: false),
                    tree: tree).StopEarly(Splits.Holdout(0.25), patience: 20).Fit(HasCategories(name) ? WithCategories(x, 6) : x, labels,
                        new FitOptions { Seed = 1465 });
            }
        }
    }

    private static bool HasCategories(string name) => name.EndsWith("categories", StringComparison.Ordinal);

    // Everything that the other language must reproduce, in one list.
    private static double[] Results(BoostedTreesClassificationModel model, Tensor<double> x) =>
    [
        model.TreeCount, model.StartingLogOdds, .. model.PredictLogOdds(x), .. model.PredictProbabilities(x),
        .. model.PredictLabels(x), model.CountNewCategories(x).RowCount,
    ];

    // Replaces the numbers of the first column, which lie between 0 and 1, by the categories 0, 10, 20 and so on.
    private static Tensor<double> WithCategories(Tensor<double> x, int count) => Tensor.Create(
        [.. x.Select((value, i) => i % 3 == 0 ? 10 * Math.Floor(count * value) : value)], x.Lengths);

    // The F# half makes the same 1,000 rows. Every seventh value is missing. Two of the eight categories are new to the model.
    private static Tensor<double> NewRows(string name)
    {
        var random = new Philox(5);
        var x = Tensor.Create([.. Enumerable.Range(0, 3000).Select(i =>
        {
            var value = random.NextDouble();
            return i % 7 == 0 ? double.NaN : value;
        })], [1000, 3]);
        return HasCategories(name) ? WithCategories(x, 8) : x;
    }

    private static byte[] Bits(double[] values) => [.. values.SelectMany(BitConverter.GetBytes)];

    private static void InFolder(Action<string> test)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { } shared)
        {
            test(shared);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-trees-");
        try
        {
            test(folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
