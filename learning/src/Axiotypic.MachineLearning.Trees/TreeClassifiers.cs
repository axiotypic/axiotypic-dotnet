// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Creates plans for fitting trees to an outcome with two labels.</summary>
public static class TreeClassifiers
{
    /// <summary>Fits trees one after another to predict the probability of the positive label.</summary>
    /// <remarks>
    /// <para>Boosting works on the log odds, ln(p / (1 − p)) for a probability p. It starts from the log odds of the positive
    /// share of the training weight. Each tree then lowers the log loss, which is −ln of the probability that the model gives to
    /// the label of a row.</para>
    /// <para>Let S be the sum over a leaf of weight × (outcome − p), with outcome 1 for a positive row and 0 for a negative one.
    /// Let C be the sum of weight × p(1 − p), which measures how fast S changes. The leaf moves the log odds of its rows by
    /// S / (C + <see cref="RegressionTreeRegressor.L2Penalty"/>), times the learning rate, after
    /// <see cref="RegressionTreeRegressor.L1Penalty"/> has brought S closer to 0. A split needs C to be at least 0.001 on
    /// both sides.</para>
    /// <para>If the outcome is rare, C is about the number of positive rows that the model expects in the leaf. In a leaf with 20
    /// rows and p = 0.001 it is only 0.02, so one positive row moves the log odds by about 50 times the learning rate. Raise
    /// <see cref="RegressionTreeRegressor.MinRowsPerLeaf"/> or the second penalty to prevent that.</para>
    /// <para>A share is rounded to the nearest whole number of rows or columns, and to at least one.</para>
    /// </remarks>
    /// <param name="trees">Number of trees. With early stopping this is the largest number.</param>
    /// <param name="learningRate">Part of each tree's correction to use, above 0 and at most 1. A smaller part needs more
    /// trees and often predicts new rows better.</param>
    /// <param name="positiveWeight">What to multiply the weight of each positive row by. With a value above 1 the probabilities
    /// are too high. See <see cref="BoostedTreesClassifier.PositiveWeight"/>.</param>
    /// <param name="labelRule">The two labels, the threshold and what happens at a tie, or null for the labels 1 and 0 and
    /// a threshold of 0.5.</param>
    /// <param name="tree">The limits and penalties of each tree, or null for the defaults of
    /// <see cref="TreeRegressors.RegressionTree"/>.</param>
    /// <param name="rowShare">Share of the training rows that each tree learns from, above 0 and at most 1. Each tree draws a new
    /// sample, in which no row occurs twice.</param>
    /// <param name="columnShare">Share of the columns that each tree can split on, above 0 and at most 1. Each tree draws a new
    /// sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number of trees is not positive, the learning rate or a share is not
    /// above 0 and at most 1, or the positive weight is not positive and finite.</exception>
    public static BoostedTreesClassifier BoostedTrees(int trees = 100, double learningRate = 0.1, double positiveWeight = 1,
        LabelRule? labelRule = null, RegressionTreeRegressor? tree = null, double rowShare = 1, double columnShare = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trees);
        TreeRegressors.CheckShare(learningRate, nameof(learningRate));
        TreeRegressors.CheckShare(rowShare, nameof(rowShare));
        TreeRegressors.CheckShare(columnShare, nameof(columnShare));

        // The comparison is false for NaN.
        if (!(positiveWeight > 0 && double.IsFinite(positiveWeight)))
        {
            throw new ArgumentOutOfRangeException(nameof(positiveWeight), positiveWeight,
                "The weight must be positive and finite.");
        }

        return new BoostedTreesClassifier(trees, learningRate, positiveWeight, labelRule,
            tree ?? TreeRegressors.RegressionTree(), rowShare, columnShare);
    }
}
