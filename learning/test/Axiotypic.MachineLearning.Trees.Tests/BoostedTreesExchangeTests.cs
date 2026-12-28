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

    private static readonly string[] s_names = ["squared", "huber", "absolute"];

    [Fact]
    public void Save() => InFolder(folder =>
    {
        SaveAll(folder);
        Assert.Equal(6, Directory.GetFiles(folder).Length);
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
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(model.Predict(NewRows())));
        }
    });

    private static void SaveAll(string folder)
    {
        var (x, y) = MakeData(200, 3);
        foreach (var name in s_names)
        {
            var model = TreeRegressors.BoostedTrees(50, 0.07, Loss(name), TreeRegressors.RegressionTree(maxLeaves: 8,
                minRowsPerLeaf: 5), rowShare: 0.8, columnShare: 0.7).StopEarly(Splits.Holdout(0.25)).Fit(x, y);
            using (var file = File.Create(Path.Combine(folder, name + ".trees")))
            {
                model.Save(file);
            }

            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(model.Predict(NewRows())));
        }
    }

    // The F# half makes the same 1,000 rows. Every seventh value is missing.
    private static Tensor<double> NewRows()
    {
        var random = new Philox(5);
        return Tensor.Create([.. Enumerable.Range(0, 3000).Select(i =>
        {
            var value = random.NextDouble();
            return i % 7 == 0 ? double.NaN : value;
        })], [1000, 3]);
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
