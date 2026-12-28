// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Learning.Explainability;

/// <summary>Explains predictions relative to an equally weighted set of reference rows.</summary>
public static partial class Shap
{
    /// <summary>Calculates exact Shapley values for a fitted regressor, including any fitted pipeline steps.</summary>
    /// <param name="model">A fitted model that scores each row independently.</param>
    /// <param name="reference">Nonempty matrix of reference rows, with one column per feature.</param>
    /// <param name="rows">Nonempty matrix of rows to explain, with the same columns in the same order.</param>
    /// <param name="groups">A partition of the zero-based column indices, or null for one input per column.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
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
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult Exact(IRegressionModel model, Tensor<double> reference, Tensor<double> rows,
        int[][]? groups = null, ShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Explain(new ShapPredictor(model), reference, rows, groups, limits, ShapMethod.Exact,
            default, null, cancellationToken);
    }

    /// <summary>Calculates exact Shapley values on the chosen scale for the classifier's positive label.</summary>
    /// <param name="model">A fitted classifier that scores each row independently.</param>
    /// <param name="reference">Nonempty matrix of equally weighted reference rows.</param>
    /// <param name="rows">Nonempty matrix of rows to explain, with the same columns in the same order.</param>
    /// <param name="output">Either <see cref="ShapOutput.Probability"/> or <see cref="ShapOutput.LogOdds"/>.</param>
    /// <param name="groups">A partition of the zero-based column indices, or null for one input per column.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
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
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult ExactBinary(IBinaryClassificationModel model, Tensor<double> reference,
        Tensor<double> rows, ShapOutput output, int[][]? groups = null, ShapLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Explain(new ShapPredictor(model, output), reference, rows, groups, limits, ShapMethod.Exact,
            default, null, cancellationToken);
    }

    private static ShapResult Explain(ShapPredictor predictor, Tensor<double> reference, Tensor<double> rows,
        int[][]? groups, ShapLimits? limits, ShapMethod method, ReadOnlySpan<double> slopes,
        FittedStandardizer? standardizer, CancellationToken cancellationToken, Sampling sampling = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(rows);
        cancellationToken.ThrowIfCancellationRequested();
        var width = predictor.Width;
        var b = RowCount(reference.Lengths, width, nameof(reference));
        var n = RowCount(rows.Lengths, width, nameof(rows));
        var inputs = groups?.Length ?? width;
        if (inputs == 0 || inputs > width)
        {
            throw new ArgumentException("Each group must contain at least one distinct column.", nameof(groups));
        }

        var (batch, batchCount) = CheckSize(b, n, width, inputs, limits ?? new ShapLimits(),
            method, standardizer is not null, sampling);
        var owners = new int[width];
        var columns = new int[width];
        var offsets = new int[inputs + 1];
        Partition(groups, owners, columns, offsets, cancellationToken);

        var background = reference.AsReadOnlyTensorSpan();
        var queries = rows.AsReadOnlyTensorSpan();
        CheckFeatures(background, predictor.AcceptsMissing, nameof(reference), cancellationToken);
        CheckFeatures(queries, predictor.AcceptsMissing, nameof(rows), cancellationToken);

        predictor.Progress = limits?.Progress;
        predictor.Progress?.Begin(batchCount, (long)n * sampling.Pairs);
        var values = new double[n * inputs];
        var predictions = new double[n];
        var errors = sampling.Pairs > 1 ? new double[values.Length] : null;
        double baseline;
        if (method == ShapMethod.Permutation)
        {
            baseline = sampling.Calculate(predictor, reference, rows, columns, offsets, batch,
                predictions, values, errors, cancellationToken);
        }
        else if (method == ShapMethod.Linear)
        {
            var linear = new LinearContributions(predictor, standardizer, width, batch);
            baseline = linear.Calculate(background, queries, slopes, columns, offsets,
                predictions, values, cancellationToken);
        }
        else
        {
            baseline = Enumerate(predictor, background, queries, owners, inputs, batch, predictions,
                values, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new ShapResult(baseline, predictions, values, columns, offsets, predictor.Output,
            predictor.PositiveLabel, b, predictor.EvaluationCount, predictor.BatchCount, method,
            sampling.Pairs, sampling.Pairs == 0 ? null : sampling.Seed, errors);
    }

    private static double Enumerate(ShapPredictor predictor, in ReadOnlyTensorSpan<double> background,
        in ReadOnlyTensorSpan<double> queries, int[] owners, int inputs, int batch,
        double[] predictions, double[] values, CancellationToken cancellationToken)
    {
        // Only enumeration needs a bit per input. Reuse the one-based column owners as subset masks.
        for (var column = 0; column < owners.Length; column++)
        {
            owners[column] = 1 << (owners[column] - 1);
        }

        var means = new double[1 << inputs];
        var scores = new DenseSubsets(predictor, owners, batch, means.Length - 1);
        var weights = ExactContributions.Weights(inputs);

        // The empty subset is common to all queries. With every input present all reference rows give the same score.
        means[0] = scores.Mean(background, queries, 0, 0, cancellationToken);
        for (var row = 0; row < predictions.Length; row++)
        {
            for (var mask = 1; mask < means.Length - 1; mask++)
            {
                means[mask] = scores.Mean(background, queries, row, mask, cancellationToken);
            }

            means[^1] = scores.Mean(background, queries, row, means.Length - 1, cancellationToken);
            predictions[row] = means[^1];
            ExactContributions.Calculate(means, weights, values.AsSpan(row * inputs, inputs), row, cancellationToken);
        }

        return means[0];
    }

    private static int RowCount(ReadOnlySpan<nint> lengths, int width, string name)
    {
        if (lengths.Length != 2 || lengths[0] is <= 0 or > int.MaxValue || width <= 0 || lengths[1] != width)
        {
            throw new ArgumentException($"Expected a nonempty matrix with {width} columns.", name);
        }

        return (int)lengths[0];
    }

    private static (int Batch, long BatchCount) CheckSize(int b, int n, int width, int inputs,
        ShapLimits limits, ShapMethod method, bool standardize, Sampling sampling)
    {
        if (limits.MaxBatchRows < 1 || limits.MaxEvaluations < 1 || limits.MaxBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limits), "All limits must be positive.");
        }

        // The subset table needs one slot per bit pattern. Check before shifting, even for an unlimited budget.
        var enumerate = method == ShapMethod.Exact;
        if (enumerate && inputs > 30)
        {
            throw new NotSupportedException($"Exact enumeration needs 2^{inputs} entries. At most 30 inputs fit.");
        }

        var subsets = enumerate ? 1 << inputs : 0;
        // Score the reference once for the baseline. Each mixed subset or order prefix takes another
        // pass over every reference row. Both directions reuse the complete query prediction.
        var mixedPerQuery = method switch
        {
            ShapMethod.Exact => subsets - 2,
            ShapMethod.Permutation => 2L * sampling.Pairs * (inputs - 1),
            _ => 0L,
        };
        var passes = 1 + (Int128)n * mixedPerQuery;
        var evaluations = passes * b + n;
        if (evaluations > limits.MaxEvaluations)
        {
            throw new NotSupportedException($"Need {evaluations} scores. The limit is {limits.MaxEvaluations}.");
        }

        var linear = method == ShapMethod.Linear;
        var batch = Math.Min(limits.MaxBatchRows, linear ? Math.Max(b, n) : b);
        var cells = !linear || standardize ? (long)batch * width : 0;
        var values = (long)n * inputs;
        if (cells > Array.MaxLength || values > Array.MaxLength || width > Array.MaxLength ||
            inputs >= Array.MaxLength || n > Array.MaxLength)
        {
            throw new NotSupportedException("A prediction batch or result exceeds the maximum array length.");
        }

        // Count result storage once and batch storage once per concurrent worker.
        Int128 bytes = sizeof(int) * (2L * width + inputs + 1) + sizeof(double) * (n + values);
        var buffers = sizeof(double) * (cells + Math.Min(b, batch));
        bytes += method switch
        {
            ShapMethod.Exact => buffers + sizeof(double) * ((long)subsets + inputs),
            ShapMethod.Linear => buffers + (long)width * (Unsafe.SizeOf<CompensatedTotal>() + 2 * sizeof(double)),
            _ => sampling.Bytes(buffers, inputs, values),
        };
        if (bytes > limits.MaxBytes)
        {
            throw new NotSupportedException($"Need {bytes} bytes of array data. The limit is {limits.MaxBytes}.");
        }

        // Each pass starts a fresh batch. Only the linear methods batch complete queries together.
        // The evaluation limit above also bounds the number of batches.
        var batchesPerPass = 1 + (b - 1) / batch;
        var queryBatches = linear ? 1 + (n - 1) / batch : n;
        return (batch, (long)passes * batchesPerPass + queryBatches);
    }

    private static void Partition(int[][]? groups, int[] owners, int[] columns, int[] offsets, CancellationToken token)
    {
        var next = 0;
        for (var input = 0; input < offsets.Length - 1; input++)
        {
            token.ThrowIfCancellationRequested();
            if (groups is null)
            {
                owners[input] = input + 1;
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
                    if ((uint)column >= (uint)owners.Length || owners[column] != 0)
                    {
                        throw new ArgumentException($"Column {column} is out of range or repeated.", nameof(groups));
                    }

                    owners[column] = input + 1;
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
