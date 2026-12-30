// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Explains the difference between a fitted model's prediction and its mean score on reference rows.</summary>
/// <remarks>
/// <para>
/// Shapley additive explanations (SHAP) assign a signed contribution to each input. An input is a
/// column or a group of columns. The reference rows define the comparison and can differ from the
/// rows used to fit the model.
/// Replace one input at a time in all reference rows with its value from the row to explain (the query).
/// Track the change in mean score at each step.
/// An input's Shapley value is its average change over all possible orders of these steps. A positive value
/// raises the score. A negative value lowers it. See <see cref="ShapResult.Values"/> for how the values add up.
/// </para>
/// <para>
/// The unchanged inputs stay together in each reference row. Mixing them with the query can create
/// combinations that never occur in the data. Group columns that must change together, such as indicators
/// for the levels of a categorical feature. Grouping changes the possible orders. With interactions,
/// a group's contribution can differ from the sum of its members' separate contributions. The
/// comparison describes the fitted model and cannot establish cause and effect.
/// </para>
/// <para>
/// Use <see cref="Exact"/> or <see cref="ExactBinary"/> to consider every subset of inputs. For a supported
/// additive model, <see cref="Linear"/> or <see cref="LinearBinary"/> gives exact values from the fitted slopes.
/// For many inputs, <see cref="Permutation"/> and <see cref="PermutationBinary"/> estimate the averages by
/// sampling orders.
/// </para>
/// <para>
/// Both matrices have shape <c>[row count, model.FeatureCount]</c>. Supply only features in the order
/// and units the fitted model expects. A fitted pipeline applies its own transformations. Features must
/// be finite, except that models accepting missing values can also take <see cref="double.NaN"/>. An input
/// left out of a subset keeps its reference value, which may itself be missing. Keep the model, matrices
/// and groups unchanged until the call returns. The result owns its data.
/// </para>
/// <para>
/// Predictor exceptions propagate. If the predictor throws <see cref="OverflowException"/> and its buffer
/// contains an invalid score, a new overflow exception identifies the row and retains the original cause.
/// </para>
/// </remarks>
public static partial class Shap
{
    /// <summary>Calculates exact Shapley values for a fitted regressor, including any fitted pipeline steps.</summary>
    /// <param name="model">A fitted model that scores each row independently.</param>
    /// <param name="reference">Nonempty matrix of equally weighted rows, one column per model feature.</param>
    /// <param name="rows">Nonempty matrix of rows to explain, with the same columns in the same order.</param>
    /// <param name="groups">Nonempty groups covering each zero-based column index exactly once,
    /// or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked between prediction batches and during enumeration.</param>
    /// <returns>The reference mean, each prediction and one signed contribution per input and query row.</returns>
    /// <remarks>
    /// <para>
    /// For each subset, take the included inputs from the query and all others together from each reference
    /// row in turn. Average the predictions of these rows. To find the change when an input enters,
    /// compare the mean for the preceding inputs with the mean after adding that input.
    /// </para>
    /// <para>
    /// All orders have equal weight. With three inputs, A enters first in two of the six orders, after
    /// B alone in one, after C alone in one and last in two. The four corresponding changes therefore
    /// have weights 2/6, 1/6, 1/6 and 2/6. Reusing subset means avoids listing all the orders.
    /// </para>
    /// <para>
    /// Each additional input doubles the number of subsets. The limit is 30 inputs after grouping,
    /// and <see cref="ShapLimits.MaxEvaluations"/> can rule out smaller requests. For a large number
    /// of inputs, see <see cref="Permutation"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// Explain the last row of a standardized ridge regression in the original feature units.
    /// <code language="csharp">
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    ///
    /// var reference = Tensor.Create&lt;double&gt;([8, 1, 8, 7, 12, 1, 12, 7], [4, 2]);
    /// var rows = Tensor.Create&lt;double&gt;([12, 7], [1, 2]);
    /// var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 1));
    /// var model = plan.Fit(reference, [2, 4, 5, 15]);
    /// var result = Shap.Exact(model, reference, rows);
    /// var prediction = result.BaseValue + result.Values[0, 0] + result.Values[0, 1]; // 6.5 + 2.8 + 2.4
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A matrix has the wrong shape, a feature is invalid or
    /// the groups do not partition the feature columns.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not positive.</exception>
    /// <exception cref="NotSupportedException">More than 30 inputs after grouping, a buffer too large for an array,
    /// or a request beyond the work or storage limit.</exception>
    /// <exception cref="ArithmeticException">The predictor returned a nonfinite score.</exception>
    /// <exception cref="OverflowException">A prediction or contribution overflowed.</exception>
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
    /// <param name="groups">Nonempty groups covering each zero-based column index exactly once,
    /// or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked between prediction batches and during enumeration.</param>
    /// <returns>The reference mean, query scores and signed contributions, all on the selected scale.</returns>
    /// <remarks>
    /// As in <see cref="Exact"/>, each subset takes its inputs from the query and the rest from the reference.
    /// The method averages the classifier's scores on the selected scale before taking differences. For example,
    /// reference probabilities of 0.5 and 0.9 give a base probability of 0.7. On the log odds scale the base is
    /// <c>(ln(1) + ln(9)) / 2 = ln(3)</c>, which corresponds to a probability of 0.75.
    /// The decision threshold only selects a label. It has no effect on these scores. For many inputs,
    /// see <see cref="PermutationBinary"/>. For logistic regression on the log odds scale,
    /// <see cref="LinearBinary"/> gives exact contributions without enumerating subsets.
    /// </remarks>
    /// <example>
    /// The classifier gives label 2 a probability of about 33.21%, below the 0.8 threshold, so it
    /// chooses label 7. Each contribution still explains the probability of label 2. Multiply the
    /// first contribution by 100 to see its increase of about 4.11 percentage points.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    ///
    /// var reference = Tensor.Create&lt;double&gt;([0, 0, 0, 1, 1, 0, 1, 1], [4, 2]);
    /// var rows = Tensor.Create&lt;double&gt;([1, 1], [1, 2]);
    /// var rule = new LabelRule(positiveLabel: 2, negativeLabel: 7, threshold: 0.8);
    /// var model = Classifiers.Logistic(1, rule).Fit(reference, [7, 7, 7, 2]);
    /// var result = Shap.ExactBinary(model, reference, rows, ShapOutput.Probability);
    ///
    /// Console.WriteLine($"Probability of {result.PositiveLabel}: {result.Predictions[0]:P2}");
    /// Console.WriteLine($"First input: {100 * result.Values[0, 0]:F2} percentage points");
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A matrix has the wrong shape, a feature is invalid or
    /// the groups do not partition the feature columns.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not positive or <paramref name="output"/>
    /// is neither probability nor log odds.</exception>
    /// <exception cref="NotSupportedException">More than 30 inputs after grouping, a buffer too large for an array,
    /// or a request beyond the work or storage limit.</exception>
    /// <exception cref="ArithmeticException">The classifier returned a nonfinite score or a probability
    /// outside [0, 1].</exception>
    /// <exception cref="OverflowException">A score or contribution overflowed.</exception>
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
        if (inputs == 1 && method != ShapMethod.Linear)
        {
            // The only order goes straight from the reference mean to the prediction.
            var mean = predictor.Baseline(background, new double[batch], cancellationToken);
            baseline = mean.Center;
            for (var row = 0; row < n; row++)
            {
                var prediction = predictor.Query(queries, row, predictions, cancellationToken);
                var change = new CompensatedTotal();
                change.Add(prediction);
                change.Subtract(mean);
                values[row] = CheckFinite(change.DivideBy(1), row, 0);
                predictor.Progress?.CompletePairs(sampling.Pairs);
            }
        }
        else if (method == ShapMethod.Permutation)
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

        var fullMask = (1 << inputs) - 1;
        var buffer = new double[batch];
        var baseline = predictor.Baseline(background, buffer, cancellationToken);
        var scores = new DenseSubsets(predictor, owners, buffer);
        var effects = new ExactContributions(inputs);
        for (var row = 0; row < predictions.Length; row++)
        {
            for (var mask = 1; mask < fullMask; mask++)
            {
                effects.Add(mask, scores.Mean(background, queries, row, mask, cancellationToken));
            }

            var prediction = predictor.Query(queries, row, predictions, cancellationToken);
            effects.Finish(baseline, prediction, values.AsSpan(row * inputs, inputs), row);
        }

        return baseline.Center;
    }

    internal static double CheckFinite(double value, int row, int input) => double.IsFinite(value)
        ? value : throw new OverflowException($"Nonfinite SHAP result for query row {row}, input {input}.");

    internal static int RowCount(ReadOnlySpan<nint> lengths, int width, string name)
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
        limits.CheckPositive(nameof(limits));

        // Enumeration uses a positive int for the subset count. Check before shifting.
        var enumerate = method == ShapMethod.Exact;
        if (enumerate && inputs > 30)
        {
            throw new NotSupportedException($"Exact enumeration needs 2^{inputs} subsets. At most 30 inputs fit.");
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
        var needsFeatures = linear ? standardize : inputs > 1;
        var cells = needsFeatures ? (long)batch * width : 0;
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
            ShapMethod.Exact => buffers + (inputs == 1 ? 0 : ExactContributions.Bytes(inputs)),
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
                    if ((next & 1023) == 0)
                    {
                        token.ThrowIfCancellationRequested();
                    }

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

    internal static void CheckFeatures(in ReadOnlyTensorSpan<double> matrix, bool acceptsMissing, string name,
        CancellationToken token)
    {
        for (var row = 0; row < matrix.Lengths[0]; row++)
        {
            for (var column = 0; column < matrix.Lengths[1]; column++)
            {
                if ((column & 1023) == 0)
                {
                    token.ThrowIfCancellationRequested();
                }

                var value = matrix[row, column];
                if (!(double.IsFinite(value) || (acceptsMissing && double.IsNaN(value))))
                {
                    throw new ArgumentException($"Invalid feature at row {row}, column {column}.", name);
                }
            }
        }
    }
}
