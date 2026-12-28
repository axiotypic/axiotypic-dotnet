// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Trees;

internal static class TreeStudy
{
    public static double[] Inputs { get; } = [1, 2, 3, 4];
    public static double[] Targets { get; } = [0, 0, 10, 10];

    // One row per observation, with a single feature.
    public static Tensor<double> Column(params double[] values) => Tensor.Create(values, [values.Length, 1]);

    public static BoostedTreesRegressionModel FitBoosted(int trees)
    {
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
        var plan = TreeRegressors.BoostedTrees(trees: trees, learningRate: 0.5, tree: tree);
        return plan.Fit(Column(Inputs), Targets);
    }
}
