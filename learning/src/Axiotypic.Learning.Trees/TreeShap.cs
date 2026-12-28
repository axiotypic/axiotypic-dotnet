// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Learning.Explainability;

namespace Axiotypic.Learning.Trees;

/// <summary>Exact Shapley values for fitted regression trees with one input per column.</summary>
public static class TreeShap
{
    /// <summary>Explains each prediction relative to the mean over all supplied reference rows.</summary>
    /// <param name="model">A <see cref="RegressionTreeModel"/> or <see cref="BoostedTreesRegressionModel"/>.</param>
    /// <param name="reference">Nonempty reference matrix. Every row has equal weight.</param>
    /// <param name="rows">Nonempty query matrix with the same columns in the same order.</param>
    /// <param name="limits">Work and storage limits, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked during input validation, prediction and traversal.</param>
    /// <remarks>
    /// The call borrows the matrices. A missing value follows the fitted direction at each cut.
    /// Each reference and query row counts as one evaluation. Node visits include those predictions and
    /// every walk that combines a query and a reference row. No batch predictor is called.
    /// For groups of columns and fitted pipelines, use <see cref="Shap.Exact"/> or <see cref="Shap.Permutation"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The model or a matrix is null.</exception>
    /// <exception cref="ArgumentException">A matrix shape is invalid, a feature is infinite or a limit is invalid.</exception>
    /// <exception cref="NotSupportedException">The model is unsupported or a limit is exceeded.</exception>
    /// <exception cref="OverflowException">A prediction or contribution is not finite.</exception>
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
        var width = model.FeatureCount;
        var count = RowCount(reference.Lengths, width, nameof(reference));
        var queries = RowCount(rows.Lengths, width, nameof(rows));
        var depth = Math.Min(width, splits);
        CheckSize(limits, count, queries, width, depth);
        var background = reference.AsReadOnlyTensorSpan();
        var inputs = rows.AsReadOnlyTensorSpan();
        Validate(background, nameof(reference), cancellationToken);
        Validate(inputs, nameof(rows), cancellationToken);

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

    private static int RowCount(ReadOnlySpan<nint> lengths, int width, string name)
    {
        if (lengths.Length != 2 || lengths[0] is <= 0 or > int.MaxValue || lengths[1] != width)
        {
            throw new ArgumentException($"Expected a nonempty matrix with {width} columns.", name);
        }

        return (int)lengths[0];
    }

    private static void Validate(in ReadOnlyTensorSpan<double> matrix, string name, CancellationToken token)
    {
        for (var row = 0; row < matrix.Lengths[0]; row++)
        {
            for (var column = 0; column < matrix.Lengths[1]; column++)
            {
                if ((column & 1023) == 0)
                {
                    token.ThrowIfCancellationRequested();
                }

                if (double.IsInfinity(matrix[row, column]))
                {
                    throw new ArgumentException($"Infinite feature at row {row}, column {column}.", name);
                }
            }
        }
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
