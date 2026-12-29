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
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(rows);
        cancellationToken.ThrowIfCancellationRequested();
        limits ??= new TreeShapLimits();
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
        var count = Shap.RowCount(reference.Lengths, width, nameof(reference));
        var queries = Shap.RowCount(rows.Lengths, width, nameof(rows));
        var depth = Math.Min(width, splits);
        CheckSize(limits, count, queries, width, depth);
        var background = reference.AsReadOnlyTensorSpan();
        var inputs = rows.AsReadOnlyTensorSpan();
        Shap.CheckFeatures(background, acceptsMissing: true, nameof(reference), cancellationToken);
        Shap.CheckFeatures(inputs, acceptsMissing: true, nameof(rows), cancellationToken);

        var walk = new TreeShapWalk(model, background, inputs, depth, limits.MaxNodeVisits, cancellationToken);
        var baseline = new CompensatedTotal();
        for (var other = 0; other < count; other++)
        {
            baseline.Add(walk.Predict(background, other));
        }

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

        return new ShapResult(baseline.DivideBy(count), predictions, values, columns, offsets,
            ShapOutput.Prediction, null, count, (long)count + queries, 0, ShapMethod.Tree, 0, null, null, walk.Visits);
    }

    private static void CheckSize(TreeShapLimits limits, int count, int queries, int width, int depth)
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

        var cells = (long)queries * width;
        if (cells > Array.MaxLength || queries > Array.MaxLength || width >= Array.MaxLength)
        {
            throw new NotSupportedException("A result buffer exceeds the maximum array length.");
        }

        var bytes = sizeof(double) * (queries + cells) + sizeof(int) * (2L * width + 1)
            + TreeShapWalk.WorkspaceBytes(width, depth);
        if (bytes > limits.MaxBytes)
        {
            throw new NotSupportedException($"Need {bytes} bytes of array data. The limit is {limits.MaxBytes}.");
        }
    }
}
