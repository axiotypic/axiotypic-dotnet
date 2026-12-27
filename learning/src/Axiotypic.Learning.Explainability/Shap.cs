// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning.Explainability;

/// <summary>Explains predictions relative to an equally weighted set of reference rows.</summary>
public static class Shap
{
    /// <summary>Calculates exact Shapley values for a fitted regressor, including any fitted pipeline steps.</summary>
    /// <param name="model">A fitted model that scores each row independently.</param>
    /// <param name="reference">Nonempty matrix of reference rows, with one column per feature.</param>
    /// <param name="rows">Nonempty matrix of rows to explain, with the same columns in the same order.</param>
    /// <param name="groups">A partition of the zero-based column indices, or null for one input per column.</param>
    /// <param name="limits">Bounds on the work and storage, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked between prediction batches and during enumeration.</param>
    /// <remarks>
    /// The call borrows the matrices and groups. For each subset it takes the included inputs from the query and
    /// all other inputs together from one reference row at a time. The model's own exceptions propagate.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A shape, feature, group or limit is invalid.</exception>
    /// <exception cref="NotSupportedException">More than 30 inputs after grouping, a buffer too large for an array,
    /// or a request beyond the work or storage limit.</exception>
    /// <exception cref="ArithmeticException">A prediction or contribution is not finite.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult Exact(IRegressionModel model, Tensor<double> reference, Tensor<double> rows,
        int[][]? groups = null, ShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Explain(model.PredictInto, model.FeatureCount, model.AcceptsMissingFeatures, ShapOutput.Prediction,
            null, reference, rows, groups, limits, cancellationToken);
    }

    /// <summary>Calculates exact Shapley values on the chosen scale for the classifier's positive label.</summary>
    /// <param name="model">A fitted classifier that scores each row independently.</param>
    /// <param name="reference">Nonempty matrix of equally weighted reference rows.</param>
    /// <param name="rows">Nonempty matrix of rows to explain, with the same columns in the same order.</param>
    /// <param name="output">Either <see cref="ShapOutput.Probability"/> or <see cref="ShapOutput.LogOdds"/>.</param>
    /// <param name="groups">A partition of the zero-based column indices, or null for one input per column.</param>
    /// <param name="limits">Bounds on the work and storage, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked between prediction batches and during enumeration.</param>
    /// <remarks>
    /// The call borrows the matrices and groups. It averages predictions on the selected scale before taking
    /// differences. The decision threshold is irrelevant. The model's own exceptions propagate.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A shape, feature, group, limit or output scale is invalid.</exception>
    /// <exception cref="NotSupportedException">More than 30 inputs after grouping, a buffer too large for an array,
    /// or a request beyond the work or storage limit.</exception>
    /// <exception cref="ArithmeticException">A score or contribution is nonfinite, including infinite log odds.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult ExactBinary(IBinaryClassificationModel model, Tensor<double> reference,
        Tensor<double> rows, ShapOutput output, int[][]? groups = null, ShapLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        DenseSubsets.Predict predict = output switch
        {
            ShapOutput.Probability => model.PredictProbabilitiesInto,
            ShapOutput.LogOdds => model.PredictLogOddsInto,
            _ => throw new ArgumentOutOfRangeException(nameof(output)),
        };
        return Explain(predict, model.FeatureCount, model.AcceptsMissingFeatures, output, model.LabelRule.PositiveLabel,
            reference, rows, groups, limits, cancellationToken);
    }

    private static ShapResult Explain(DenseSubsets.Predict predict, int width, bool acceptsMissing, ShapOutput output,
        double? positiveLabel, Tensor<double> reference, Tensor<double> rows, int[][]? groups, ShapLimits? limits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(rows);
        cancellationToken.ThrowIfCancellationRequested();
        var b = RowCount(reference.Lengths, width, nameof(reference));
        var n = RowCount(rows.Lengths, width, nameof(rows));
        var inputs = groups?.Length ?? width;
        if (inputs == 0 || inputs > width)
        {
            throw new ArgumentException("Each group must contain at least one distinct column.", nameof(groups));
        }

        var batch = CheckSize(b, n, width, inputs, limits ?? new ShapLimits());
        var bits = new int[width];
        var columns = new int[width];
        var offsets = new int[inputs + 1];
        Partition(groups, bits, columns, offsets, cancellationToken);

        var background = reference.AsReadOnlyTensorSpan();
        var queries = rows.AsReadOnlyTensorSpan();
        CheckFeatures(background, acceptsMissing, nameof(reference), cancellationToken);
        CheckFeatures(queries, acceptsMissing, nameof(rows), cancellationToken);

        var means = new double[1 << inputs];
        var scores = new DenseSubsets(predict, bits, batch, means.Length - 1);
        var values = new double[n * inputs];
        var predictions = new double[n];
        var weights = ExactContributions.Weights(inputs);

        // The empty subset is common to all queries. With every input present all reference rows give the same score.
        means[0] = scores.Mean(background, queries, 0, 0, cancellationToken);
        for (var row = 0; row < n; row++)
        {
            for (var mask = 1; mask < means.Length - 1; mask++)
            {
                means[mask] = scores.Mean(background, queries, row, mask, cancellationToken);
            }

            means[^1] = scores.Mean(background, queries, row, means.Length - 1, cancellationToken);
            predictions[row] = means[^1];
            ExactContributions.Calculate(means, weights, values.AsSpan(row * inputs, inputs), row, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new ShapResult(means[0], predictions, values, columns, offsets, output, positiveLabel, b,
            scores.EvaluationCount, scores.BatchCount);
    }

    private static int RowCount(ReadOnlySpan<nint> lengths, int width, string name)
    {
        if (lengths.Length != 2 || lengths[0] is <= 0 or > int.MaxValue || width <= 0 || lengths[1] != width)
        {
            throw new ArgumentException($"Expected a nonempty matrix with {width} columns.", name);
        }

        return (int)lengths[0];
    }

    private static int CheckSize(int b, int n, int width, int inputs, ShapLimits limits)
    {
        if (limits.MaxBatchRows < 1 || limits.MaxEvaluations < 1 || limits.MaxBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limits), "All limits must be positive.");
        }

        // The subset table needs one slot per bit pattern. Check before shifting, even for an unlimited budget.
        if (inputs > 30)
        {
            throw new NotSupportedException($"Exact enumeration needs 2^{inputs} entries. At most 30 inputs fit.");
        }

        var subsets = 1 << inputs;
        var evaluations = b + (Int128)n * (1 + (long)b * (subsets - 2));
        if (evaluations > limits.MaxEvaluations)
        {
            throw new NotSupportedException($"Need {evaluations} scores. The limit is {limits.MaxEvaluations}.");
        }

        var batch = Math.Min(limits.MaxBatchRows, b);
        var cells = (long)batch * width;
        var values = (long)n * inputs;
        if (cells > Array.MaxLength || values > Array.MaxLength || width > Array.MaxLength || n > Array.MaxLength)
        {
            throw new NotSupportedException("A prediction batch or result exceeds the maximum array length.");
        }

        // Include the two column maps, offsets, prediction buffers, subset table, result and weights.
        var bytes = sizeof(int) * (2L * width + inputs + 1) +
            sizeof(double) * (cells + batch + subsets + n + values + inputs);
        if (bytes > limits.MaxBytes)
        {
            throw new NotSupportedException($"Need {bytes} bytes of array data. The limit is {limits.MaxBytes}.");
        }

        return batch;
    }

    private static void Partition(int[][]? groups, int[] bits, int[] columns, int[] offsets, CancellationToken token)
    {
        var next = 0;
        for (var input = 0; input < offsets.Length - 1; input++)
        {
            token.ThrowIfCancellationRequested();
            if (groups is null)
            {
                bits[input] = 1 << input;
                columns[next++] = input;
            }
            else
            {
                if (groups[input] is not { Length: > 0 } group)
                {
                    throw new ArgumentException($"Group {input} is empty.", nameof(groups));
                }

                foreach (var column in group)
                {
                    if ((uint)column >= (uint)bits.Length || bits[column] != 0)
                    {
                        throw new ArgumentException($"Column {column} is out of range or repeated.", nameof(groups));
                    }

                    bits[column] = 1 << input;
                    columns[next++] = column;
                }
            }

            offsets[input + 1] = next;
        }

        if (next != columns.Length)
        {
            throw new ArgumentException("The groups must cover every column.", nameof(groups));
        }
    }

    private static void CheckFeatures(in ReadOnlyTensorSpan<double> matrix, bool acceptsMissing, string name,
        CancellationToken token)
    {
        for (var row = 0; row < matrix.Lengths[0]; row++)
        {
            token.ThrowIfCancellationRequested();
            for (var column = 0; column < matrix.Lengths[1]; column++)
            {
                var value = matrix[row, column];
                if (!(double.IsFinite(value) || (acceptsMissing && double.IsNaN(value))))
                {
                    throw new ArgumentException($"Invalid feature at row {row}, column {column}.", name);
                }
            }
        }
    }
}
