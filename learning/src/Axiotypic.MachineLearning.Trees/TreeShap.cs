// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Explains fitted regression trees with one exact Shapley value per feature column.</summary>
public static class TreeShap
{
    /// <summary>Divides the difference between a prediction and the mean reference prediction among the features.</summary>
    /// <param name="model">A <see cref="RegressionTreeModel"/> or <see cref="BoostedTreesRegressionModel"/>
    /// with no columns marked as categorical.</param>
    /// <param name="reference">A nonempty matrix of comparison rows. Each row gets equal weight.</param>
    /// <param name="rows">A nonempty matrix of observations to explain. Both matrices must use the same
    /// feature order and units as training. NaN follows the fitted missing direction.</param>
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
    /// <exception cref="ArgumentException">A matrix shape is invalid or a feature is infinite.</exception>
    /// <exception cref="NotSupportedException">The model is unsupported, a column is marked as categorical,
    /// or the calculation exceeds a work or storage limit.</exception>
    /// <exception cref="OverflowException">A prediction or contribution is nonfinite.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult Exact(IRegressionModel model, Tensor<double> reference, Tensor<double> rows,
        TreeShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        var (count, queries, depth) = Measure(model, reference, rows, cancellationToken);
        limits ??= new TreeShapLimits();
        var width = model.FeatureCount;
        CheckRows(limits, count, queries);
        CheckStorage(limits, queries, width, sizeof(int) * (2L * width + 1) + TreeShapWalk.WorkspaceBytes(width, depth));
        var background = reference.AsReadOnlyTensorSpan();
        var inputs = rows.AsReadOnlyTensorSpan();
        Shap.CheckFeatures(background, acceptsMissing: true, nameof(reference), cancellationToken);
        Shap.CheckFeatures(inputs, acceptsMissing: true, nameof(rows), cancellationToken);

        var walk = new TreeShapWalk(model, background, inputs, depth, limits.MaxNodeVisits, cancellationToken);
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
            ShapOutput.Prediction, null, count, (long)count + queries, 0, ShapMethod.Tree, 0, null, null, walk.Visits);
    }

    /// <summary>Divides the difference between a prediction and the mean reference prediction among pairs of features.</summary>
    /// <param name="model">A <see cref="RegressionTreeModel"/> or <see cref="BoostedTreesRegressionModel"/>
    /// with no columns marked as categorical.</param>
    /// <param name="reference">A nonempty matrix of comparison rows. Each row gets equal weight.</param>
    /// <param name="rows">A nonempty matrix of observations to explain. Both matrices must use the same
    /// feature order and units as training. NaN follows the fitted missing direction.</param>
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
    /// <exception cref="ArgumentException">A matrix shape is invalid, a feature is infinite, or the inputs are empty or
    /// repeat a column.</exception>
    /// <exception cref="NotSupportedException">The model is unsupported, a column is marked as categorical,
    /// or the calculation exceeds a work or storage limit.</exception>
    /// <exception cref="OverflowException">A prediction, contribution or interaction is nonfinite.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static TreeShapInteractions Interactions(IRegressionModel model, Tensor<double> reference, Tensor<double> rows,
        int[]? inputs = null, TreeShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        var (count, queries, depth) = Measure(model, reference, rows, cancellationToken);
        limits ??= new TreeShapLimits();
        var width = model.FeatureCount;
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
            + TreeShapWalk.WorkspaceBytes(width, depth) + PairTotals.WorkspaceBytes(size, width, depth));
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

        var pairs = new PairTotals(chosen, width, depth, cancellationToken);
        var background = reference.AsReadOnlyTensorSpan();
        var observations = rows.AsReadOnlyTensorSpan();
        Shap.CheckFeatures(background, acceptsMissing: true, nameof(reference), cancellationToken);
        Shap.CheckFeatures(observations, acceptsMissing: true, nameof(rows), cancellationToken);

        var walk = new TreeShapWalk(model, background, observations, depth, limits.MaxNodeVisits, cancellationToken, pairs);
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

    private static (int Count, int Queries, int Depth) Measure(IRegressionModel model, Tensor<double> reference,
        Tensor<double> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(rows);
        cancellationToken.ThrowIfCancellationRequested();
        var splits = model switch
        {
            RegressionTreeModel tree => tree.Nodes.Length / 2,
            BoostedTreesRegressionModel forest => forest.Nodes.Length / 2,
            _ => throw new NotSupportedException("Use TreeShap with a fitted regression tree or boosted regression trees."),
        };
        if (model is RegressionTreeModel { Categories.Count: > 0 } or BoostedTreesRegressionModel { Categories.Count: > 0 })
        {
            throw new NotSupportedException("TreeShap does not support columns marked as categories yet. Use Shap.Exact or "
                + "Shap.Permutation.");
        }

        var width = model.FeatureCount;
        return (Shap.RowCount(reference.Lengths, width, nameof(reference)), Shap.RowCount(rows.Lengths, width, nameof(rows)),
            Math.Min(width, splits));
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
