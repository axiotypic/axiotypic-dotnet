// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

public static partial class Shap
{
    /// <summary>Estimates Shapley values for a fitted regressor from random orders and their reverses.</summary>
    /// <param name="model">A fitted regressor that scores each row independently.</param>
    /// <param name="reference">Nonempty matrix of equally weighted reference rows.</param>
    /// <param name="rows">Nonempty matrix of query rows with the same columns in the same order.</param>
    /// <param name="pairs">Positive number of independent draws per query. Each draw pairs an order with its reverse.</param>
    /// <param name="seed">Seed for replay. Every query uses the same orders.</param>
    /// <param name="groups">Nonempty groups covering each zero-based column index exactly once,
    /// or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="maxDegreeOfParallelism">Positive worker limit. The default is one.
    /// Higher values require a model that supports concurrent prediction calls.</param>
    /// <param name="cancellationToken">Checked between prediction batches and orders.</param>
    /// <returns>The reference mean, query predictions, estimated contributions and, for two or more pairs,
    /// their standard errors.</returns>
    /// <remarks>
    /// Replace inputs in a random order, then start again in reverse order. In each direction, record the
    /// change in mean prediction over all reference rows when each input takes its query value. Average
    /// the two changes for each input, then average across pairs. Pairing puts an input that entered early
    /// in one direction late in the other. With two inputs, one pair covers both possible orders.
    /// See <see cref="ShapResult.StandardErrors"/> for the uncertainty due to sampling orders.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A shape, feature, group, count or limit is invalid.</exception>
    /// <exception cref="NotSupportedException">The request exceeds a work, storage or array limit.</exception>
    /// <exception cref="ArithmeticException">A prediction, pair average, contribution or error is nonfinite.</exception>
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult Permutation(IRegressionModel model, Tensor<double> reference,
        Tensor<double> rows, int pairs, ulong seed, int[][]? groups = null, ShapLimits? limits = null,
        int maxDegreeOfParallelism = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Explain(new ShapPredictor(model), reference, rows, groups, limits, ShapMethod.Permutation,
            default, null, cancellationToken, new Sampling(pairs, seed, maxDegreeOfParallelism));
    }

    /// <summary>Estimates Shapley values for the positive label by sampling input orders and their reverses.</summary>
    /// <param name="model">A fitted classifier that scores each row independently.</param>
    /// <param name="reference">Nonempty matrix of equally weighted reference rows.</param>
    /// <param name="rows">Nonempty matrix of query rows with the same columns in the same order.</param>
    /// <param name="output">Either <see cref="ShapOutput.Probability"/> or <see cref="ShapOutput.LogOdds"/>.</param>
    /// <param name="pairs">Positive number of independent draws per query. Each draw pairs an order with its reverse.</param>
    /// <param name="seed">Seed for replay. Every query uses the same orders.</param>
    /// <param name="groups">Nonempty groups covering each zero-based column index exactly once,
    /// or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="maxDegreeOfParallelism">Positive worker limit. The default is one.
    /// Higher values require a model that supports concurrent prediction calls.</param>
    /// <param name="cancellationToken">Checked between prediction batches and orders.</param>
    /// <returns>The reference mean, query scores, estimated contributions and, for two or more pairs,
    /// their standard errors, all on the selected scale.</returns>
    /// <remarks>
    /// As in <see cref="Permutation"/>, average each input's change in score across both directions of
    /// each pair and then across pairs. Each step averages the scores of all reference rows on the scale
    /// chosen for the positive label. The decision threshold has no effect. Reusing the orders across
    /// queries can make their sampling errors correlated.
    /// </remarks>
    /// <example>
    /// Estimate how many percentage points the first feature adds to the probability of label 1.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    ///
    /// var reference = Tensor.Create&lt;double&gt;([0, 0, 0, 0, 1, 1, 1, 0, 1, 1, 1, 0], [4, 3]);
    /// var rows = Tensor.Create&lt;double&gt;([1, 1, 1], [1, 3]);
    /// var model = Classifiers.Logistic(penalty: 1).Fit(reference, [0, 0, 0, 1]);
    /// var result = Shap.PermutationBinary(model, reference, rows, ShapOutput.Probability, pairs: 64, seed: 42);
    /// var points = 100 * result.Values[0, 0]; // About 3.83 percentage points.
    /// var standardError = 100 * result.StandardErrors[0, 0]; // About 0.0011 percentage points.
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A shape, feature, group, count, scale or limit is invalid.</exception>
    /// <exception cref="NotSupportedException">The request exceeds a work, storage or array limit.</exception>
    /// <exception cref="ArithmeticException">A score, pair average, contribution or error is nonfinite,
    /// or a probability is outside [0, 1].</exception>
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult PermutationBinary(IBinaryClassificationModel model, Tensor<double> reference,
        Tensor<double> rows, ShapOutput output, int pairs, ulong seed, int[][]? groups = null, ShapLimits? limits = null,
        int maxDegreeOfParallelism = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Explain(new ShapPredictor(model, output), reference, rows, groups, limits, ShapMethod.Permutation,
            default, null, cancellationToken, new Sampling(pairs, seed, maxDegreeOfParallelism));
    }
}
