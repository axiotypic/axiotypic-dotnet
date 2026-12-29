// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Creates plans for fitting trees to numeric targets.</summary>
public static class TreeRegressors
{
    /// <summary>Fits one tree by splitting the leaf with the largest reduction in penalized squared error.</summary>
    /// <param name="maxLeaves">Maximum number of leaves, including the root if it never splits.</param>
    /// <param name="maxDepth">Maximum number of splits on a path. Zero keeps only the root.</param>
    /// <param name="minRowsPerLeaf">Minimum training rows on each side of a split. For boosted trees with row weights, this
    /// is the minimum total weight.</param>
    /// <param name="minGain">A split must reduce the total penalized squared error by more than this amount.</param>
    /// <param name="l1Penalty">Penalty per unit of absolute leaf value, in units of half the squared error.</param>
    /// <param name="l2Penalty">Penalty per unit of squared leaf value, in units of squared error.</param>
    /// <param name="categories">The columns that hold categories and the limits for rare ones, or null if every column holds
    /// numbers.</param>
    /// <exception cref="ArgumentOutOfRangeException">A leaf or row limit is not positive, depth is negative,
    /// or a gain or penalty is negative or not finite.</exception>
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

    /// <summary>Fits trees one after another, so that each one reduces the errors that the trees before it leave.</summary>
    /// <param name="trees">Number of trees. With early stopping this is the largest number.</param>
    /// <param name="learningRate">Part of each tree's correction to use, above 0 and at most 1. A smaller part needs more
    /// trees and often predicts new rows better.</param>
    /// <param name="loss">The loss to reduce, or null for <see cref="RegressionLoss.Squared"/>.</param>
    /// <param name="tree">The limits and penalties of each tree, or null for the defaults of <see cref="RegressionTree"/>.</param>
    /// <param name="rowShare">Share of the training rows that each tree learns from, above 0 and at most 1. Each tree draws a new
    /// sample, in which no row occurs twice.</param>
    /// <param name="columnShare">Share of the columns that each tree can split on, above 0 and at most 1. Each tree draws a new
    /// sample.</param>
    /// <remarks>A share is rounded to the nearest whole number of rows or columns, and to at least one.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The number of trees is not positive, or the learning rate or a share is
    /// not above 0 and at most 1.</exception>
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
