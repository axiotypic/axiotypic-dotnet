// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

public static partial class Shap
{
    /// <summary>Calculates exact Shapley values from the slopes of ordinary least squares or ridge regression.</summary>
    /// <param name="model">The fitted regression, optionally preceded by its fitted standardizer.</param>
    /// <param name="reference">Nonempty matrix of equally weighted reference rows on the original input scale.</param>
    /// <param name="rows">Nonempty matrix of rows to explain, with the same columns in the same order.</param>
    /// <param name="groups">Nonempty groups covering each zero-based column index exactly once,
    /// or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked between batches and while computing contributions.</param>
    /// <returns>The mean reference prediction, query predictions and exact contributions in input order.</returns>
    /// <remarks>
    /// <para>
    /// Each column changes the prediction by its slope times the difference between the query value and
    /// the reference mean for that column. For example, a slope of 3, a query value of 5 and a mean of 7
    /// give <c>3 × (5 - 7) = -6</c>. A fitted standardizer first transforms both matrices using the
    /// centers and scales learned during training. The mean of the transformed reference values
    /// can differ from zero when the reference population differs from the training population.
    /// </para>
    /// <para>
    /// The intercept cancels when taking differences. Add the contributions of the columns in each group.
    /// Since the change is the same in every order, only the reference and query rows need scoring.
    /// For a different regressor, including a custom implementation, use <see cref="Exact"/> or
    /// <see cref="Permutation"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// Fit <c>5 + 2x − 3y</c> on four rows. Use just two of them as the reference, so x and y both
    /// have reference mean 1. At (4, 0), x adds 2 × (4 − 1) = 6. The slope for y is negative, but y
    /// is below its reference mean, so it also raises the prediction by −3 × (0 − 1) = 3.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    ///
    /// var training = Tensor.Create&lt;double&gt;([0, 0, 0, 2, 2, 0, 2, 2], [4, 2]);
    /// var model = Regressors.OrdinaryLeastSquares().Fit(training, [5, -1, 9, 3]);
    /// var reference = Tensor.Create&lt;double&gt;([0, 0, 2, 2], [2, 2]);
    /// var rows = Tensor.Create&lt;double&gt;([4, 0], [1, 2]);
    /// var result = Shap.Linear(model, reference, rows);
    /// var changes = result.GetValues(0);
    /// Console.WriteLine(result.BaseValue + changes[0] + changes[1]); // 4 + 6 + 3 = 13, up to rounding.
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A matrix has the wrong shape, a feature is invalid or
    /// the groups do not partition the feature columns.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not positive.</exception>
    /// <exception cref="NotSupportedException">The model is not a supported least squares or ridge
    /// regression, or the request exceeds a work, storage or array limit.</exception>
    /// <exception cref="ArithmeticException">The model returned a nonfinite score.</exception>
    /// <exception cref="OverflowException">A transformed value, prediction or contribution overflowed.</exception>
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult Linear(IRegressionModel model, Tensor<double> reference, Tensor<double> rows,
        int[][]? groups = null, ShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        // A saved pipeline can be loaded with the interface as its type argument.
        (IRegressionModel fit, FittedStandardizer? standardizer) = model switch
        {
            FittedPipeline<OrdinaryLeastSquaresRegressionModel> p => (p.Model, p.Standardizer),
            FittedPipeline<RidgeRegressionModel> p => (p.Model, p.Standardizer),
            FittedPipeline<IRegressionModel> p => (p.Model, p.Standardizer),
            FittedPipeline<RegressionModel> p => (p.Model, p.Standardizer),
            _ => (model, null),
        };
        ReadOnlySpan<double> slopes = fit switch
        {
            OrdinaryLeastSquaresRegressionModel leastSquares => leastSquares.Slopes,
            RidgeRegressionModel ridge => ridge.Slopes,
            _ => throw new NotSupportedException("Linear requires a least squares or ridge regression."),
        };

        return Explain(new ShapPredictor(fit), reference, rows, groups, limits, ShapMethod.Linear,
            slopes, standardizer, cancellationToken);
    }

    /// <summary>Calculates exact Shapley values from a fitted logistic regression on the log-odds scale.</summary>
    /// <param name="model">The fitted logistic regression, optionally preceded by its fitted standardizer.</param>
    /// <param name="reference">Nonempty matrix of equally weighted reference rows on the original input scale.</param>
    /// <param name="rows">Nonempty matrix of rows to explain, with the same columns in the same order.</param>
    /// <param name="output">Must be <see cref="ShapOutput.LogOdds"/>.</param>
    /// <param name="groups">Nonempty groups covering each zero-based column index exactly once,
    /// or null to explain each column separately.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked between batches and while computing contributions.</param>
    /// <returns>The mean reference log odds, query log odds and contributions for the positive label.</returns>
    /// <remarks>
    /// Logistic regression adds the effects of the columns on the log odds scale. As in <see cref="Linear"/>,
    /// multiply each fitted slope by the column's change from its reference mean on the fitted scale and
    /// sum within each group. The decision threshold has no effect.
    /// On the probability scale, the change can depend on other inputs. Use <see cref="ExactBinary"/> or
    /// <see cref="PermutationBinary"/> for that scale.
    /// </remarks>
    /// <example>
    /// A log odds contribution of zero leaves the odds unchanged. Exponentiating a contribution
    /// gives a multiplier for the odds of the positive label. For example, a multiplier of 1.5
    /// means the odds rise by 50%. The probability change depends on the starting odds.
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
    /// var result = Shap.LinearBinary(model, reference, rows, ShapOutput.LogOdds);
    /// var multiplier = Math.Exp(result.Values[0, 0]);
    /// var logOdds = result.BaseValue + result.Values[0, 0] + result.Values[0, 1];
    /// Console.WriteLine($"First input multiplies the odds of label 2 by {multiplier:F2}");
    /// Console.WriteLine($"Probability of label 2: {1 / (1 + Math.Exp(-logOdds)):P2}");
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A matrix has the wrong shape, a feature is invalid or
    /// the groups do not partition the feature columns.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="output"/> is not
    /// <see cref="ShapOutput.LogOdds"/> or a limit is not positive.</exception>
    /// <exception cref="NotSupportedException">The classifier is not a supported logistic regression,
    /// or the request exceeds a work, storage or array limit.</exception>
    /// <exception cref="ArithmeticException">The classifier returned nonfinite log odds.</exception>
    /// <exception cref="OverflowException">A transformed value, score or contribution overflowed.</exception>
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult LinearBinary(IBinaryClassificationModel model, Tensor<double> reference,
        Tensor<double> rows, ShapOutput output, int[][]? groups = null, ShapLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (output != ShapOutput.LogOdds)
        {
            throw new ArgumentOutOfRangeException(nameof(output), "LinearBinary requires log odds.");
        }

        (IBinaryClassificationModel fit, FittedStandardizer? standardizer) = model switch
        {
            FittedClassificationPipeline<LogisticClassificationModel> p => (p.Model, p.Standardizer),
            FittedClassificationPipeline<IBinaryClassificationModel> p => (p.Model, p.Standardizer),
            FittedClassificationPipeline<BinaryClassificationModel> p => (p.Model, p.Standardizer),
            _ => (model, null),
        };
        if (fit is not LogisticClassificationModel logistic)
        {
            throw new NotSupportedException("LinearBinary requires a logistic regression.");
        }

        return Explain(new ShapPredictor(fit, output), reference, rows, groups, limits, ShapMethod.Linear,
            logistic.Slopes, standardizer, cancellationToken);
    }
}
