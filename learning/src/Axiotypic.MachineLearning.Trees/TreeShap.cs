// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Explains fitted trees with one exact Shapley value per feature column.</summary>
public static class TreeShap
{
    /// <summary>Divides the difference between a prediction and the mean reference prediction among the features.</summary>
    /// <param name="model">A <see cref="RegressionTreeModel"/> or <see cref="BoostedTreesRegressionModel"/>.</param>
    /// <param name="reference">A nonempty matrix of comparison rows. Each row gets equal weight.</param>
    /// <param name="rows">A nonempty matrix of observations to explain. Both matrices must use the same
    /// feature order, units and category codes as training. NaN and new categories follow the fitted missing direction.</param>
    /// <param name="limits">Positive limits on rows, node visits and array storage, or null for the defaults.</param>
    /// <param name="cancellationToken">A token checked during input validation, prediction and tree traversal.</param>
    /// <returns>A base value, the predictions and signed contributions in prediction units. For query
    /// <c>i</c>, adding the entries of <c>GetValues(i)</c> to <c>BaseValue</c> gives <c>Predictions[i]</c>
    /// up to rounding.</returns>
    /// <remarks>
    /// Imagine starting from one reference row and replacing its features with the query values one at a time.
    /// A feature's contribution is the change when it enters, averaged over all possible orders and reference
    /// rows. TreeSHAP computes this average by walking the trees. The choice of reference sets the comparison.
    /// These changes describe model predictions and do not establish cause and effect.
    /// <para>The method borrows both matrices. Each reference and query row counts as one evaluation.
    /// Node visits include those predictions and every walk pairing a query with a reference row.
    /// For groups of columns or fitted pipelines, use <see cref="Shap.Exact"/> or <see cref="Shap.Permutation"/>.</para>
    /// </remarks>
    /// <example>
    /// The tree predicts 0 and 10 on the reference rows, so the base value is 5. The only feature
    /// accounts for the entire difference between 5 and the query prediction of 10.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.Trees;
    ///
    /// var x = Tensor.Create&lt;double&gt;([1, 2], [2, 1]);
    /// var model = TreeRegressors.RegressionTree(maxLeaves: 2).Fit(x, [0, 10]);
    /// var query = Tensor.Create&lt;double&gt;([2], [1, 1]);
    /// var result = TreeShap.Exact(model, x, query);
    /// var contribution = result.GetValues(0)[0]; // 5
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The model or a matrix is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is zero or negative.</exception>
    /// <exception cref="ArgumentException">A matrix shape is invalid, a feature is infinite or a marked column contains
    /// a value other than NaN or an integer from zero to <see cref="int.MaxValue"/>.</exception>
    /// <exception cref="NotSupportedException">The model is unsupported or the calculation exceeds a work or storage
    /// limit.</exception>
    /// <exception cref="OverflowException">A prediction or contribution is nonfinite.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult Exact(IRegressionModel model, Tensor<double> reference, Tensor<double> rows,
        TreeShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ThrowIfNullOrCanceled(model, reference, rows, cancellationToken);
        return Explain(Read(model), reference, rows, ShapOutput.Prediction, null, limits, cancellationToken);
    }

    /// <summary>Divides the difference between the log odds of a row and their mean over the reference rows among the
    /// features of a classifier.</summary>
    /// <param name="model">A <see cref="BoostedTreesClassificationModel"/>.</param>
    /// <param name="reference">A nonempty matrix of comparison rows. Each row gets equal weight.</param>
    /// <param name="rows">A nonempty matrix of observations to explain. Both matrices must use the same feature order,
    /// units and category codes as training. NaN and new categories follow the fitted missing direction.</param>
    /// <param name="output">Must be <see cref="ShapOutput.LogOdds"/>.</param>
    /// <param name="limits">Positive limits on rows, node visits and array storage, or null for the defaults.</param>
    /// <param name="cancellationToken">A token checked during input validation, prediction and tree traversal.</param>
    /// <returns>The mean log odds over the reference rows, the log odds of each query and signed contributions to them.
    /// All are for the label in <see cref="ShapResult.PositiveLabel"/>, even for a row that the model gives the other
    /// label. For query <c>i</c>, adding the entries of <c>GetValues(i)</c> to <c>BaseValue</c> gives
    /// <c>Predictions[i]</c> up to rounding.</returns>
    /// <remarks>
    /// The calculation is the one in <see cref="Exact"/>, with log odds in place of the prediction. It uses only the
    /// trees that the model kept after early stopping. <see cref="BoostedTreesClassificationModel.StartingLogOdds"/> is
    /// part of the base value and of every prediction, so it cancels in the contributions.
    /// <para>A contribution of <c>c</c> multiplies the odds by <c>exp(c)</c>. The change in probability also depends on
    /// where the odds start, so these numbers do not add up as probabilities. To explain probabilities, use
    /// <see cref="Shap.ExactBinary"/> or <see cref="Shap.PermutationBinary"/>. The base value is a mean of log odds. It can
    /// differ from the log odds of the mean probability.</para>
    /// </remarks>
    /// <example>
    /// The log odds are −2 or 2 on the reference rows, so the base value is 0. The only feature accounts for the log
    /// odds of 2 at the query. It multiplies the odds of the positive label by about 7.4.
    /// <code>
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.Explainability;
    /// using Axiotypic.MachineLearning.Trees;
    ///
    /// var x = Tensor.Create&lt;double&gt;([1, 2, 3, 4], [4, 1]);
    /// var tree = TreeRegressors.RegressionTree(maxLeaves: 2);
    /// var model = TreeClassifiers.BoostedTrees(trees: 1, learningRate: 1, tree: tree).Fit(x, [0, 0, 1, 1]);
    /// var query = Tensor.Create&lt;double&gt;([4], [1, 1]);
    /// var result = TreeShap.ExactBinary(model, x, query, ShapOutput.LogOdds);
    /// var contribution = result.GetValues(0)[0]; // 2
    /// var multiplier = Math.Exp(contribution);   // 7.389
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The model or a matrix is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="output"/> is not <see cref="ShapOutput.LogOdds"/>, or
    /// a limit is zero or negative.</exception>
    /// <exception cref="ArgumentException">A matrix shape is invalid, a feature is infinite or a marked column contains
    /// a value other than NaN or an integer from zero to <see cref="int.MaxValue"/>.</exception>
    /// <exception cref="NotSupportedException">The model is unsupported or the calculation exceeds a work or storage
    /// limit.</exception>
    /// <exception cref="OverflowException">A prediction or contribution is nonfinite.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult ExactBinary(IBinaryClassificationModel model, Tensor<double> reference, Tensor<double> rows,
        ShapOutput output, TreeShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ThrowIfNullOrCanceled(model, reference, rows, cancellationToken);
        if (output != ShapOutput.LogOdds)
        {
            throw new ArgumentOutOfRangeException(nameof(output), output, "TreeShap.ExactBinary requires log odds. To explain "
                + "probabilities, use Shap.ExactBinary or Shap.PermutationBinary.");
        }

        if (model is not BoostedTreesClassificationModel classifier)
        {
            throw new NotSupportedException("Use TreeShap.ExactBinary with a fitted classifier of boosted trees.");
        }

        return Explain(new FittedTrees(classifier.Ensemble), reference, rows, output, classifier.LabelRule.PositiveLabel,
            limits, cancellationToken);
    }

    /// <summary>Divides the difference between a prediction and the mean reference prediction among pairs of features.</summary>
    /// <param name="model">A <see cref="RegressionTreeModel"/> or <see cref="BoostedTreesRegressionModel"/>.</param>
    /// <param name="reference">A nonempty matrix of comparison rows. Each row gets equal weight.</param>
    /// <param name="rows">A nonempty matrix of observations to explain. Both matrices must use the same
    /// feature order, units and category codes as training. NaN and new categories follow the fitted missing direction.</param>
    /// <param name="inputs">Distinct zero-based feature columns to include, in the order you want for the tables, or
    /// null for every column. The storage grows with the square of their number.</param>
    /// <param name="limits">Positive limits on rows, node visits and array storage, or null for the defaults.</param>
    /// <param name="cancellationToken">A token checked during input validation, prediction and tree traversal.</param>
    /// <returns>One symmetric table per query in prediction units. Each of its rows adds up to the value that
    /// <see cref="Exact"/> gives for that feature, up to rounding.</returns>
    /// <remarks>
    /// Start from one reference row and switch its features to the query values in a random order, with the pair in one
    /// place. Compare the change when both features of the pair switch there with the sum of the changes when only one
    /// does. The interaction is the mean of that difference over all orders and reference rows. Each of the two cells
    /// for the pair gets half. What is left of each feature's SHAP value goes on the diagonal.
    /// <para>All features take part in the orders, including those you leave out of <paramref name="inputs"/>. Leaving
    /// one out does not change the cells between the others. Its interactions with them stay on the diagonal.</para>
    /// <para>These numbers describe the model. A large interaction does not establish cause and effect.</para>
    /// <para>The method borrows the matrices and copies <paramref name="inputs"/>. It visits the same nodes as
    /// <see cref="Exact"/>. At each split where the two rows disagree, it also updates one sum for every chosen feature
    /// already on the path. <see cref="TreeShapLimits.MaxNodeVisits"/> does not count these updates.</para>
    /// </remarks>
    /// <example>
    /// The model returns 1 if both features are 1, and otherwise 0. The whole difference comes from the pair.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning.Trees;
    ///
    /// var x = Tensor.Create&lt;double&gt;([0, 0, 0, 1, 1, 0, 1, 1], [4, 2]);
    /// var model = TreeRegressors.RegressionTree().Fit(x, [0, 0, 0, 1]);
    /// var reference = Tensor.Create&lt;double&gt;([0, 0], [1, 2]);
    /// var query = Tensor.Create&lt;double&gt;([1, 1], [1, 2]);
    /// var result = TreeShap.Interactions(model, reference, query);
    /// var alone = result.Values[0, 0, 0];    // 0
    /// var together = result.Values[0, 0, 1]; // 0.5, and the same in [0, 1, 0]
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The model or a matrix is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is zero or negative, or an input is not a feature column.</exception>
    /// <exception cref="ArgumentException">A matrix shape is invalid, a feature is infinite, a marked column contains a
    /// value other than NaN or an integer from zero to <see cref="int.MaxValue"/>, or the inputs are empty or repeat a
    /// column.</exception>
    /// <exception cref="NotSupportedException">The model is unsupported or the calculation exceeds a work or storage
    /// limit.</exception>
    /// <exception cref="OverflowException">A prediction, contribution or interaction is nonfinite.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static TreeShapInteractions Interactions(IRegressionModel model, Tensor<double> reference, Tensor<double> rows,
        int[]? inputs = null, TreeShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ThrowIfNullOrCanceled(model, reference, rows, cancellationToken);
        var trees = Read(model);
        var width = trees.Width;
        var count = Shap.RowCount(reference.Lengths, width, nameof(reference));
        var queries = Shap.RowCount(rows.Lengths, width, nameof(rows));
        limits ??= new TreeShapLimits();
        var size = inputs?.Length ?? width;
        if (size == 0 || size > width)
        {
            throw new ArgumentException($"Choose from 1 to {width} distinct columns.", nameof(inputs));
        }

        CheckRows(limits, count, queries);
        var cells = (long)size * size;
        if (cells > Array.MaxLength)
        {
            throw new NotSupportedException("A result buffer exceeds the maximum array length.");
        }

        // Besides the tables, store a total for each query, the chosen columns and one row of contributions.
        CheckStorage(limits, queries, cells, sizeof(double) * ((long)queries + width) + sizeof(int) * (long)size
            + TreeShapWalk.WorkspaceBytes(trees) + PairTotals.WorkspaceBytes(size, width, trees.Depth));
        var chosen = new int[size];
        for (var i = 0; i < size; i++)
        {
            var column = inputs is null ? i : inputs[i];
            if (column < 0 || column >= width)
            {
                throw new ArgumentOutOfRangeException(nameof(inputs), column, $"The columns run from 0 to {width - 1}.");
            }

            chosen[i] = column;
        }

        var pairs = new PairTotals(chosen, width, trees.Depth, cancellationToken);
        var background = reference.AsReadOnlyTensorSpan();
        var observations = rows.AsReadOnlyTensorSpan();
        CheckFeatures(background, trees.Categories, nameof(reference), cancellationToken);
        CheckFeatures(observations, trees.Categories, nameof(rows), cancellationToken);

        var walk = new TreeShapWalk(trees, background, observations, limits.MaxNodeVisits, cancellationToken, pairs);
        var baseline = MeanPrediction(ref walk, background, count);
        var predictions = new double[queries];
        var values = new double[queries * (int)cells];
        var others = new double[queries];
        var contributions = new double[width];
        for (var row = 0; row < queries; row++)
        {
            predictions[row] = walk.Predict(observations, row);
            walk.Explain(row, count, contributions);
            pairs.Write(row, count, contributions, values.AsSpan(row * (int)cells, (int)cells));
            var rest = new CompensatedTotal();
            for (var column = 0; column < width; column++)
            {
                if (!pairs.Contains(column))
                {
                    rest.Add(contributions[column]);
                }
            }

            others[row] = rest.DivideBy(1);
            if (!double.IsFinite(others[row]))
            {
                throw new OverflowException($"Contribution outside the double range for query row {row}, other inputs.");
            }
        }

        return new TreeShapInteractions(baseline, predictions, chosen, values, others, count, walk.Visits);
    }

    private static ShapResult Explain(in FittedTrees trees, Tensor<double> reference, Tensor<double> rows, ShapOutput output,
        double? positiveLabel, TreeShapLimits? limits, CancellationToken cancellationToken)
    {
        var width = trees.Width;
        var count = Shap.RowCount(reference.Lengths, width, nameof(reference));
        var queries = Shap.RowCount(rows.Lengths, width, nameof(rows));
        limits ??= new TreeShapLimits();
        CheckRows(limits, count, queries);
        CheckStorage(limits, queries, width, sizeof(int) * (2L * width + 1) + TreeShapWalk.WorkspaceBytes(trees));
        var background = reference.AsReadOnlyTensorSpan();
        var inputs = rows.AsReadOnlyTensorSpan();
        CheckFeatures(background, trees.Categories, nameof(reference), cancellationToken);
        CheckFeatures(inputs, trees.Categories, nameof(rows), cancellationToken);

        var walk = new TreeShapWalk(trees, background, inputs, limits.MaxNodeVisits, cancellationToken);
        var baseline = MeanPrediction(ref walk, background, count);
        var predictions = new double[queries];
        var values = new double[queries * width];
        for (var row = 0; row < queries; row++)
        {
            predictions[row] = walk.Predict(inputs, row);
            walk.Explain(row, count, values.AsSpan(row * width, width));
        }

        var columns = new int[width];
        var offsets = new int[width + 1];
        for (var column = 0; column < width; column++)
        {
            if ((column & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            columns[column] = column;
            offsets[column + 1] = column + 1;
        }

        return new ShapResult(baseline, predictions, values, columns, offsets,
            output, positiveLabel, count, (long)count + queries, 0, ShapMethod.Tree, 0, null, null, walk.Visits);
    }

    private static void ThrowIfNullOrCanceled(object model, Tensor<double> reference, Tensor<double> rows,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(rows);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static FittedTrees Read(IRegressionModel model) => model switch
    {
        RegressionTreeModel tree => new FittedTrees(tree),
        BoostedTreesRegressionModel boosted => new FittedTrees(boosted.Ensemble),
        _ => throw new NotSupportedException("Use TreeShap with a fitted regression tree or boosted regression trees."),
    };

    // Like prediction, check every marked column, even one that no split uses.
    private static void CheckFeatures(in ReadOnlyTensorSpan<double> matrix, IReadOnlyList<TrainingCategories> categories,
        string name, CancellationToken cancellationToken)
    {
        Shap.CheckFeatures(matrix, acceptsMissing: true, name, cancellationToken);
        for (var row = 0; row < matrix.Lengths[0] && categories.Count > 0; row++)
        {
            for (var i = 0; i < categories.Count; i++)
            {
                if ((i & 1023) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var column = categories[i].Column;
                var value = matrix[row, column];
                if (!CategoryColumns.IsCategory(value))
                {
                    throw CategoryColumns.InvalidCategory(column, value, name);
                }
            }
        }
    }

    private static double MeanPrediction(ref TreeShapWalk walk, in ReadOnlyTensorSpan<double> reference, int count)
    {
        var total = new CompensatedTotal();
        for (var row = 0; row < count; row++)
        {
            total.Add(walk.Predict(reference, row));
        }

        return total.DivideBy(count);
    }

    private static void CheckRows(TreeShapLimits limits, int count, int queries)
    {
        if (limits.MaxEvaluations < 1 || limits.MaxNodeVisits < 1 || limits.MaxBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limits), "All limits must be positive.");
        }

        var evaluations = (long)count + queries;
        if (evaluations > limits.MaxEvaluations)
        {
            throw new NotSupportedException($"Need {evaluations} scores. The limit is {limits.MaxEvaluations}.");
        }
    }

    // Each query needs its prediction and the given number of cells. The other bytes cover everything else.
    private static void CheckStorage(TreeShapLimits limits, int queries, long cells, long otherBytes)
    {
        if (queries > Array.MaxLength || cells >= Array.MaxLength || queries * cells > Array.MaxLength)
        {
            throw new NotSupportedException("A result buffer exceeds the maximum array length.");
        }

        var bytes = sizeof(double) * (queries + queries * cells) + otherBytes;
        if (bytes > limits.MaxBytes)
        {
            throw new NotSupportedException($"Need {bytes} bytes of array data. The limit is {limits.MaxBytes}.");
        }
    }
}
