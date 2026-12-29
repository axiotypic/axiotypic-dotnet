// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Creates plans for fitting trees to an outcome with two labels.</summary>
public static class TreeClassifiers
{
    /// <summary>Configures boosted trees to estimate the probability of the positive label.</summary>
    /// <param name="trees">Positive number of trees to fit, or the maximum for early stopping.</param>
    /// <param name="learningRate">Fraction of each tree's change in log odds to add, greater than zero and at most one.</param>
    /// <param name="positiveWeight">Positive finite multiplier for positive training rows. The default is one.
    /// See <see cref="BoostedTreesClassifier.PositiveWeight"/> for the effect on probabilities.</param>
    /// <param name="labelRule">Labels, threshold and tie rule. By default, probabilities of at least 0.5
    /// give label 1 and lower probabilities give label 0.</param>
    /// <param name="tree">Limits, penalties and category settings for each tree, or null for the defaults
    /// of <see cref="TreeRegressors.RegressionTree"/>.</param>
    /// <param name="rowShare">Fraction of training rows sampled without replacement for each tree, in (0, 1].</param>
    /// <param name="columnShare">Fraction of columns available for splitting in each tree, in (0, 1].</param>
    /// <returns>A plan to fit to a feature matrix and one label per row. Both labels must occur in training.</returns>
    /// <remarks>
    /// The starting probability is the positive share of the training weight. Trees add corrections to the
    /// log odds <c>ln(p / (1 − p))</c>. The aim is to reduce log loss, the negative natural logarithm
    /// of the probability assigned to the observed label. Confident mistakes cost the most.
    /// <para>For a leaf, let <c>S</c> be the sum of <c>weight × (y − p)</c>, with <c>y</c> equal to one
    /// for a positive row and zero otherwise. Let <c>C</c> be the sum of <c>weight × p × (1 − p)</c>.
    /// For a numeric split, subtract the L1 penalty from the magnitude of <c>S</c> down to zero, restore
    /// its sign, then divide by <c>C + L2 penalty</c>. The learning rate scales this correction.
    /// Both sides of a split need <c>C</c> of at least 0.001. For an unsplit tree the denominator
    /// uses at least 0.001 for <c>C</c>. With rare outcomes a small denominator can lead to a large
    /// step. Consider a larger minimum leaf size or L2 penalty.</para>
    /// <para>Sample sizes round to the nearest integer, with halves rounded up and a minimum of one.</para>
    /// </remarks>
    /// <example>
    /// At first both labels have probability 0.5. With two positives in the right leaf, S is 1 and C is 0.5.
    /// The first tree adds 2 to the log odds there, giving a probability of about 0.881.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.Trees;
    ///
    /// var x = Tensor.Create&lt;double&gt;([1, 2, 3, 4], [4, 1]);
    /// var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
    /// var plan = TreeClassifiers.BoostedTrees(trees: 1, learningRate: 1, tree: tree);
    /// var model = plan.Fit(x, [0, 0, 1, 1]);
    /// var probabilities = model.PredictProbabilities(x);
    /// var labels = model.PredictLabels(x); // 0, 0, 1, 1
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">The tree count is not positive, the learning rate
    /// or a sampling fraction is outside (0, 1], or the positive weight is not positive and finite.</exception>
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
