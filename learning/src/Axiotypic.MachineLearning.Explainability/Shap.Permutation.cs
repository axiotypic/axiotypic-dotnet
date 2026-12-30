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
    /// <param name="pairs">Positive number of pairs per query. Each pair uses a randomly chosen order
    /// and its reverse. Orders can repeat.</param>
    /// <param name="seed">Seed for the random orders. All queries use the same sequence, so sampling
    /// errors for different queries can be correlated.</param>
    /// <param name="groups">Nonempty groups covering each zero-based column index exactly once,
    /// or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="maxDegreeOfParallelism">Positive worker limit. The default is one.
    /// Higher values require a model that supports concurrent prediction calls. At most one worker
    /// per pair is needed. Workers share the model and use separate prediction buffers.</param>
    /// <param name="cancellationToken">Checked between prediction batches and orders.</param>
    /// <returns>The reference mean, query predictions, estimated contributions and, for two or more pairs,
    /// their standard errors.</returns>
    /// <remarks>
    /// Replace inputs in a random order, then start again in reverse order. In each direction, record the
    /// change in mean prediction over all reference rows when each input takes its query value. Average
    /// the two changes for each input, then average across pairs. Pairing puts an input that entered early
    /// in one direction late in the other. With two inputs, one pair covers both possible orders.
    /// With one input the only change is the prediction minus the reference mean, regardless of
    /// the pair count. See <see cref="ShapResult.StandardErrors"/> for uncertainty due to sampling
    /// orders and <see cref="ShapLimits.MaxEvaluations"/> to compare the cost with enumeration.
    /// </remarks>
    /// <example>
    /// For the product of three inputs, moving from (0, 0, 0) to (1, 1, 1) changes the score only
    /// when the last input enters. Each input comes last in two of the six possible orders. Its
    /// exact contribution is therefore 1/3. Try one pair and then three with the same seed.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    ///
    /// var reference = Tensor.Create&lt;double&gt;([0, 0, 0], [1, 3]);
    /// var rows = Tensor.Create&lt;double&gt;([1, 1, 1], [1, 3]);
    /// var model = new Product();
    /// var one = Shap.Permutation(model, reference, rows, pairs: 1, seed: 4);
    /// var three = Shap.Permutation(model, reference, rows, pairs: 3, seed: 4);
    /// Console.WriteLine(one.Values[0, 0]); // 0.5, with no standard error from just one pair.
    /// Console.WriteLine(three.Values[0, 0]); // About 0.3333.
    /// Console.WriteLine(three.StandardErrors[0, 0]); // About 0.1667.
    ///
    /// sealed class Product : IRegressionModel
    /// {
    ///     public int FeatureCount =&gt; 3;
    ///
    ///     public double[] Predict(Tensor&lt;double&gt; features)
    ///     {
    ///         var scores = new double[features.Lengths[0]];
    ///         PredictInto(features.AsReadOnlyTensorSpan(), scores);
    ///         return scores;
    ///     }
    ///
    ///     public void PredictInto(in ReadOnlyTensorSpan&lt;double&gt; features, Span&lt;double&gt; destination)
    ///     {
    ///         for (var row = 0; row &lt; destination.Length; row++)
    ///         {
    ///             destination[row] = features[row, 0] * features[row, 1] * features[row, 2];
    ///         }
    ///     }
    /// }
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A matrix has the wrong shape, a feature is invalid or
    /// the groups do not partition the feature columns.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pairs"/>,
    /// <paramref name="maxDegreeOfParallelism"/> or a limit is not positive.</exception>
    /// <exception cref="NotSupportedException">The request exceeds a work, storage or array limit.</exception>
    /// <exception cref="ArithmeticException">The predictor returned a nonfinite score.</exception>
    /// <exception cref="OverflowException">A prediction, pair average, contribution or standard error
    /// overflowed.</exception>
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
    /// <param name="pairs">Positive number of pairs per query. Each pair uses a randomly chosen order
    /// and its reverse. Orders can repeat.</param>
    /// <param name="seed">Seed for the random orders. All queries use the same sequence, so sampling
    /// errors for different queries can be correlated.</param>
    /// <param name="groups">Nonempty groups covering each zero-based column index exactly once,
    /// or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="maxDegreeOfParallelism">Positive worker limit. The default is one.
    /// Higher values require a model that supports concurrent prediction calls. At most one worker
    /// per pair is needed. Workers share the model and use separate prediction buffers.</param>
    /// <param name="cancellationToken">Checked between prediction batches and orders.</param>
    /// <returns>The reference mean, query scores, estimated contributions and, for two or more pairs,
    /// their standard errors, all on the selected scale.</returns>
    /// <remarks>
    /// As in <see cref="Permutation"/>, average each input's change in score across both directions of
    /// each pair and then across pairs. Each step averages the scores of all reference rows on the scale
    /// chosen for the positive label. The decision threshold has no effect. On the probability scale,
    /// multiply both the contribution and its standard error by 100 to report percentage points.
    /// On the log odds scale, a supported logistic regression can use <see cref="LinearBinary"/>
    /// to avoid sampling error.
    /// </remarks>
    /// <example>
    /// Estimate how many percentage points the first feature adds to the probability of label 1.
    /// <code language="csharp">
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
    /// <exception cref="ArgumentException">A matrix has the wrong shape, a feature is invalid or
    /// the groups do not partition the feature columns.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scale is neither probability nor log odds,
    /// or <paramref name="pairs"/>, <paramref name="maxDegreeOfParallelism"/> or a limit is not positive.</exception>
    /// <exception cref="NotSupportedException">The request exceeds a work, storage or array limit.</exception>
    /// <exception cref="ArithmeticException">The classifier returned a nonfinite score or a probability
    /// outside [0, 1].</exception>
    /// <exception cref="OverflowException">A score, pair average, contribution or standard error
    /// overflowed.</exception>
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
