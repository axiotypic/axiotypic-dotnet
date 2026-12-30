// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Creates reusable training plans for predicting a number with a single tree or a sequence of trees.</summary>
public static class TreeRegressors
{
    /// <summary>Configures one tree that splits the leaf with the largest available gain first.</summary>
    /// <param name="maxLeaves">Maximum number of final predictions stored as leaves. One keeps only the root.</param>
    /// <param name="maxDepth">Maximum number of questions on any path from root to leaf. Zero prevents all splits.</param>
    /// <param name="minRowsPerLeaf">Minimum number of training rows on each side of a split. In weighted boosting
    /// this is the minimum total row weight on each side.</param>
    /// <param name="minGain">Lower bound on the improvement from a split. The gain must strictly exceed it.</param>
    /// <param name="l1Penalty">Nonnegative penalty on the magnitude of a leaf value. It can make the value zero.</param>
    /// <param name="l2Penalty">Nonnegative penalty on the square of a leaf value. It pulls predictions toward zero.</param>
    /// <param name="categories">Columns to split by category membership and their settings, or null for numeric cuts only.</param>
    /// <returns>A plan to fit to numeric targets or to use as the tree settings for boosting.</returns>
    /// <remarks>
    /// For an ordinary unweighted numeric tree, a leaf predicts the mean of its training targets by default.
    /// The gain is the reduction in the sum of squared prediction errors, including any penalties.
    /// A leaf of value <c>v</c> adds <c>2 × l1Penalty × |v| + l2Penalty × v²</c> to that sum.
    /// For example, separating targets 0 and 10 into two leaves reduces the unpenalized error from
    /// <c>(0 − 5)² + (10 − 5)² = 50</c> to zero. A minimum gain of 50 would reject that split.
    /// <para>If rounding could explain the difference between two gains, or between a gain and the minimum, they count as
    /// equal. The first column wins a tie, and then the lowest numeric cut.</para>
    /// </remarks>
    /// <example>
    /// The last row teaches the tree to send missing values to the same leaf as 4.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.Trees;
    ///
    /// var x = Tensor.Create&lt;double&gt;([1, 2, 3, 4, double.NaN], [5, 1]);
    /// var tree = TreeRegressors.RegressionTree(maxLeaves: 2).Fit(x, [0, 0, 10, 10, 10]);
    /// var rows = Tensor.Create&lt;double&gt;([1, 4, double.NaN], [3, 1]);
    /// var predictions = tree.Predict(rows); // 0, 10, 10
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">A leaf or row limit is not positive, depth is negative,
    /// or a gain or penalty is negative or nonfinite.</exception>
    public static RegressionTreeRegressor RegressionTree(int maxLeaves = 31, int maxDepth = int.MaxValue,
        int minRowsPerLeaf = 1, double minGain = 0, double l1Penalty = 0, double l2Penalty = 0, CategoryColumns? categories = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLeaves);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minRowsPerLeaf);
        CheckPenalty(minGain, nameof(minGain));
        CheckPenalty(l1Penalty, nameof(l1Penalty));
        CheckPenalty(l2Penalty, nameof(l2Penalty));
        return new RegressionTreeRegressor(maxLeaves, maxDepth, minRowsPerLeaf, minGain, l1Penalty, l2Penalty, categories);
    }

    /// <summary>Configures a sequence of trees that add corrections to a starting prediction.</summary>
    /// <param name="trees">Positive number of trees to fit, or the maximum when using early stopping.</param>
    /// <param name="learningRate">Fraction of each correction to add, greater than zero and at most one.</param>
    /// <param name="loss">How to measure errors and choose corrections, or null for <see cref="RegressionLoss.Squared"/>.</param>
    /// <param name="tree">Limits, penalties and category settings for each tree, or null for the defaults
    /// of <see cref="RegressionTree"/>.</param>
    /// <param name="rowShare">Fraction of training rows sampled without replacement for each tree, in (0, 1].</param>
    /// <param name="columnShare">Fraction of columns available for splitting in each tree, in (0, 1].</param>
    /// <returns>A reusable plan. Call <see cref="BoostedTreesRegressor.StopEarly"/> to select the number
    /// of trees on held-out rows.</returns>
    /// <remarks>
    /// With squared loss, the first prediction is the training mean and each tree learns the remaining errors.
    /// If the current prediction is 5 and the tree suggests adding 4, a learning rate of 0.25 gives 6.
    /// Each tree draws fresh samples. The sample sizes round to the nearest integer, with halves rounded up
    /// and a minimum of one. Use <see cref="FitOptions.Seed"/> to repeat the draws.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The tree count is not positive or the learning rate
    /// or a sampling fraction is outside (0, 1].</exception>
    public static BoostedTreesRegressor BoostedTrees(int trees = 100, double learningRate = 0.1, RegressionLoss? loss = null,
        RegressionTreeRegressor? tree = null, double rowShare = 1, double columnShare = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trees);
        CheckShare(learningRate, nameof(learningRate));
        CheckShare(rowShare, nameof(rowShare));
        CheckShare(columnShare, nameof(columnShare));
        return new BoostedTreesRegressor(trees, learningRate, loss ?? RegressionLoss.Squared, tree ?? RegressionTree(),
            rowShare, columnShare);
    }

    internal static void CheckShare(double value, string name)
    {
        // The comparison is false for NaN.
        if (!(value is > 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(name, value, "Supply a number above 0 and at most 1.");
        }
    }

    internal static void CheckPenalty(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(name, "Supply a finite, nonnegative value.");
        }
    }
}
