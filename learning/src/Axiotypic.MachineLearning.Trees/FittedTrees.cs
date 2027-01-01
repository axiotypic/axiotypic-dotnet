// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

// Lets a walk read any fitted model in place. A single tree fills Tree, and an ensemble fills Forest and Roots.
internal readonly ref struct FittedTrees
{
    internal FittedTrees(RegressionTreeModel model)
    {
        Width = model.FeatureCount;
        Tree = model.Nodes;
        Sets = model.CategorySets;
        Categories = model.Categories;
    }

    internal FittedTrees(BoostedEnsemble ensemble)
    {
        Width = ensemble.FeatureCount;
        Start = ensemble.Start;
        Roots = ensemble.Roots;
        Forest = ensemble.Nodes;
        Sets = ensemble.CategorySets;
        Categories = ensemble.Categories;
    }

    internal int Width { get; }

    internal double Start { get; }

    internal ReadOnlySpan<TreeNode> Tree { get; }

    internal ReadOnlySpan<BoostedNode> Forest { get; }

    internal ReadOnlySpan<int> Roots { get; }

    internal ReadOnlySpan<CategoryBins> Sets { get; }

    // Every marked column, including those that no split uses.
    internal IReadOnlyList<TrainingCategories> Categories { get; }

    // No path can have more distinct columns than this.
    internal int Depth => Math.Min(Width, Math.Max(Tree.Length, Forest.Length) / 2);
}
