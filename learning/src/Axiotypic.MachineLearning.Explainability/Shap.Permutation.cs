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
    /// <param name="pairs">Positive number of independent orders. Each includes its reverse.</param>
    /// <param name="seed">Seed for replay. Each query uses the same orders.</param>
    /// <param name="groups">A partition of column indices, or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="maxDegreeOfParallelism">Positive worker limit. Above one the model must allow concurrent calls.</param>
    /// <param name="cancellationToken">Checked between prediction batches and orders.</param>
    /// <remarks>
    /// Borrows both matrices and the groups. Two or more pairs give standard errors for sampling orders with
    /// the fit and reference fixed. A single pair gives no error estimate. Predictor exceptions propagate.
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

    /// <summary>Estimates Shapley values for the positive label on the chosen scale from random orders and their reverses.</summary>
    /// <param name="model">A fitted classifier that scores each row independently.</param>
    /// <param name="reference">Nonempty matrix of equally weighted reference rows.</param>
    /// <param name="rows">Nonempty matrix of query rows with the same columns in the same order.</param>
    /// <param name="output">Probability or log odds. Each score is on this scale before averaging.</param>
    /// <param name="pairs">Positive number of independent orders. Each includes its reverse.</param>
    /// <param name="seed">Seed for replay. Each query uses the same orders.</param>
    /// <param name="groups">A partition of column indices, or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="maxDegreeOfParallelism">Positive worker limit. Above one the model must allow concurrent calls.</param>
    /// <param name="cancellationToken">Checked between prediction batches and orders.</param>
    /// <remarks>
    /// Borrows both matrices and the groups. Two or more pairs give standard errors for sampling orders with
    /// the fit and reference fixed. A single pair gives no error estimate. Predictor exceptions propagate.
    /// </remarks>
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
