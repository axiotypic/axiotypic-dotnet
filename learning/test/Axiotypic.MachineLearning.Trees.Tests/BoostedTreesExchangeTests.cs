// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>The C# half of a check that boosted trees saved in one language predict the same in the other.</summary>
/// <remarks>
/// <c>BoostedTreesTests.fs</c> in the F# test project starts each test here in a new process, and gives both languages one
/// folder. The files in it are <c>*.trees</c>, and <c>*.bits</c> for the predictions of the model before it was saved.
/// Run alone, each test uses its own folder and does both halves.
/// </remarks>
public sealed class BoostedTreesExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_TREES_EXCHANGE";

    private static readonly string[] s_names = ["squared", "huber", "absolute", "categories"];

    [Fact]
    public void Save() => InFolder(folder =>
    {
        SaveAll(folder);
        Assert.Equal(8, Directory.GetFiles(folder).Length);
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
    }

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
        return name == "categories" ? WithCategories(x, 8) : x;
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
